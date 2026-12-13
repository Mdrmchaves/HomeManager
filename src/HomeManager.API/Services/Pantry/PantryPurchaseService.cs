using HomeManager.API.Data;
using HomeManager.API.Models.Pantry;
using HomeManager.Contracts.Pantry;
using Microsoft.EntityFrameworkCore;

namespace HomeManager.API.Services.Pantry;

public class PantryPurchaseService
{
    private const int MaxLines = 300;
    private const int MaxPage = 1_000_000;
    private const int MaxPageSize = 100;

    private readonly ApplicationDbContext m_context;
    private readonly PantryReader m_reader;
    private readonly PantryLedger m_ledger;
    private readonly PantryProductService m_products;

    public PantryPurchaseService(
        ApplicationDbContext context, PantryReader reader, PantryLedger ledger, PantryProductService products)
    {
        m_context = context;
        m_reader = reader;
        m_ledger = ledger;
        m_products = products;
    }

    public async Task<PagedResult<PurchaseDetail>> ListAsync(
        PantryCaller caller, DateOnly? from, DateOnly? to, Guid? productId, string? store, int page, int pageSize)
    {
        if (page is < 1 or > MaxPage || pageSize is < 1 or > MaxPageSize)
            throw PantryException.Validation($"page starts at 1 and pageSize goes from 1 to {MaxPageSize}");

        var query = m_context.Purchases.Where(p => p.HouseholdId == caller.HouseholdId);
        if (from is not null) query = query.Where(p => p.PurchasedOn >= from);
        if (to is not null) query = query.Where(p => p.PurchasedOn <= to);
        if (productId is not null)
        {
            await m_products.FindAsync(caller, productId.Value);
            query = query.Where(p => p.Lines.Any(l => l.ProductId == productId));
        }
        if (PantryRules.OptionalText(store, "store", 200)?.ToLowerInvariant() is { } storeText)
            query = query.Where(p => p.StoreName != null && p.StoreName.ToLower().Contains(storeText));

        var total = await query.CountAsync();
        var items = await m_reader.PurchasesAsync(query
            .OrderByDescending(p => p.PurchasedOn)
            .ThenByDescending(p => p.CreatedAt)
            .ThenBy(p => p.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize));
        return new PagedResult<PurchaseDetail>(items, page, pageSize, total);
    }

    public async Task<PurchaseDetail> GetAsync(PantryCaller caller, Guid id) =>
        (await m_reader.PurchasesAsync(
            m_context.Purchases.Where(p => p.Id == id && p.HouseholdId == caller.HouseholdId))).SingleOrDefault()
        ?? throw PantryException.NotFound("Purchase");

    public async Task<PurchaseDetail> RegisterAsync(PantryCaller caller, RegisterPurchaseRequest request)
    {
        if (request.Lines is null || request.Lines.Count is 0 or > MaxLines)
            throw PantryException.Validation($"lines must have between 1 and {MaxLines} items");

        var receiptKey = PantryRules.OptionalText(request.ReceiptKey, "receiptKey", 100);
        if (receiptKey is not null)
            await CheckReceiptIsNewAsync(caller, receiptKey);

        var operation = m_ledger.Begin(caller, MovementType.Purchase);
        var purchase = new Purchase
        {
            Id = Guid.NewGuid(),
            HouseholdId = caller.HouseholdId,
            OperationId = operation.Id,
            PurchasedOn = request.PurchasedOn,
            StoreName = PantryRules.OptionalText(request.StoreName, "storeName", 200),
            TotalAmount = PantryRules.Amount(request.TotalAmount, "totalAmount", 2),
            Currency = PantryRules.OptionalText(request.Currency, "currency", 10)?.ToUpperInvariant()
                ?? await m_context.Households.Where(h => h.Id == caller.HouseholdId).Select(h => h.DefaultCurrency).SingleAsync(),
            ReceiptKey = receiptKey,
            Source = caller.Source,
            UserId = caller.UserId,
            ApiKeyId = caller.ApiKeyId,
            CreatedAt = operation.At,
        };
        m_context.Purchases.Add(purchase);

        var created = new Dictionary<string, Product>();
        for (var i = 0; i < request.Lines.Count; i++)
            m_context.PurchaseLines.Add(
                await ToLineAsync(operation, purchase, request.Lines[i], i, request.Force, created));

        await CloseShoppingItemsAsync(operation, purchase, request.CloseShoppingItemIds ?? []);
        await m_context.SaveChangesAsync();
        return await GetAsync(caller, purchase.Id);
    }

    /// <param name="created">Products created by earlier lines of this purchase, by normalized name.</param>
    private async Task<PurchaseLine> ToLineAsync(
        PantryOperation operation, Purchase purchase, PurchaseLineRequest line, int position, bool force,
        Dictionary<string, Product> created)
    {
        if (line?.Package is not { } package)
            throw PantryException.Validation("Every line needs a package");
        if (line.ProductId is not null && line.NewProduct is not null)
            throw PantryException.Validation("A line takes productId or newProduct, not both");

        var entity = new PurchaseLine
        {
            Id = Guid.NewGuid(),
            PurchaseId = purchase.Id,
            Position = position,
            Description = PantryRules.OptionalText(line.Description, "description", 300),
            Quantity = PantryRules.Quantity(package.Quantity, "package.quantity"),
            PackageType = PantryRules.OptionalText(package.PackageType, "packageType", 50),
            Brand = PantryRules.OptionalText(package.Brand, "brand", 100),
            UnitPrice = PantryRules.Amount(line.UnitPrice, "unitPrice", 4),
            TotalPrice = PantryRules.Amount(line.TotalPrice, "totalPrice", 2),
        };

        var product = line.ProductId is { } productId ? await m_products.FindAsync(operation.Caller, productId)
            : line.NewProduct is { } newProduct ? await CreateOnceAsync(operation.Caller, newProduct, created)
            : null;
        if (product is null)
        {
            if (entity.Description is null)
                throw PantryException.Validation("description is required on a line without productId or newProduct");
            entity.PackageContent = ContentWithoutProduct(package);
            return entity;
        }

        var lot = await m_ledger.AddLotAsync(operation, product, package, purchase.PurchasedOn, force, purchase.Id);
        entity.ProductId = product.Id;
        entity.LotId = lot.Id;
        entity.PackageContent = lot.PackageContent;
        return entity;
    }

    /// <summary>Without a product the unit comes from the request: kg and l are recorded as g and ml.</summary>
    private static decimal? ContentWithoutProduct(PackageDetails package) => package.PackageContent is null
        ? null
        : PantryRules.PackageContent(package.PackageContent, package.PackageContentUnit, package.PackageContentUnit switch
        {
            QuantityUnit.G or QuantityUnit.Kg => ContentUnit.G,
            QuantityUnit.Ml or QuantityUnit.L => ContentUnit.Ml,
            _ => ContentUnit.Un,
        });

    private async Task<Product> CreateOnceAsync(
        PantryCaller caller, CreateProductRequest request, Dictionary<string, Product> created)
    {
        var name = PantryRules.NormalizeName(PantryRules.RequiredText(request.Name, "name", 200));
        if (!created.TryGetValue(name, out var product))
            return created[name] = await m_products.AddAsync(caller, request);
        if (product.ContentUnit != request.ContentUnit)
            throw PantryException.Validation($"New product '{product.Name}' appears with two different content units");
        return product;
    }

    private async Task CheckReceiptIsNewAsync(PantryCaller caller, string receiptKey)
    {
        var existing = await m_context.Purchases.AsNoTracking().FirstOrDefaultAsync(
            p => p.HouseholdId == caller.HouseholdId && p.ReceiptKey == receiptKey && p.VoidedAt == null);
        if (existing is not null)
            throw PantryException.Conflict(PantryErrorCodes.ReceiptAlreadyImported,
                $"This receipt was already imported, as the purchase of {existing.PurchasedOn:yyyy-MM-dd}", existing.Id);
    }

    /// <summary>Closes the open items asked for by id and those of the products bought.</summary>
    private async Task CloseShoppingItemsAsync(PantryOperation operation, Purchase purchase, IReadOnlyList<Guid> itemIds)
    {
        var ids = itemIds.Distinct().ToList();
        var items = m_context.ShoppingListItems.Where(i => i.HouseholdId == purchase.HouseholdId);
        if (await items.CountAsync(i => ids.Contains(i.Id)) != ids.Count)
            throw PantryException.NotFound("Shopping list item");

        var productIds = m_context.PurchaseLines.Local.Select(l => l.ProductId).Where(id => id is not null).ToList();
        var toClose = await items
            .Where(i => i.Status == ShoppingItemStatus.Open && (ids.Contains(i.Id) || productIds.Contains(i.ProductId)))
            .ToListAsync();
        foreach (var item in toClose)
        {
            item.Status = ShoppingItemStatus.Bought;
            item.ClosedByPurchaseId = purchase.Id;
            item.UpdatedAt = operation.At;
        }
    }
}
