using HomeManager.API.Data;
using HomeManager.API.Models.Pantry;
using HomeManager.API.Services.Authorization;
using HomeManager.Contracts.Pantry;
using Microsoft.EntityFrameworkCore;

namespace HomeManager.API.Services.Pantry;

public class PantryProductService
{
    private const int RecentMovements = 20;
    private const int MaxQueries = 100;

    private readonly ApplicationDbContext m_context;
    private readonly PantryReader m_reader;
    private readonly TimeProvider m_timeProvider;

    public PantryProductService(ApplicationDbContext context, PantryReader reader, TimeProvider timeProvider)
    {
        m_context = context;
        m_reader = reader;
        m_timeProvider = timeProvider;
    }

    private DateTime Now => m_timeProvider.GetUtcNow().UtcDateTime;

    // ── Reads ─────────────────────────────────────────────────────────

    public async Task<List<ProductSummary>> ListAsync(
        PantryCaller caller, Guid? categoryId, Guid? locationId, StockLevel? level)
    {
        await CheckReferencesAsync(caller, categoryId, locationId);

        List<Guid>? ids = null;
        if (locationId is not null)
        {
            var activeLots = m_context.StockLots.Where(l => l.HouseholdId == caller.HouseholdId && l.Quantity > 0);
            ids = await m_context.Products
                .Where(p => p.HouseholdId == caller.HouseholdId)
                .Where(p => activeLots.Any(l => l.ProductId == p.Id && l.LocationId == locationId)
                    || (p.DefaultLocationId == locationId && !activeLots.Any(l => l.ProductId == p.Id)))
                .Select(p => p.Id)
                .ToListAsync();
        }

        return (await m_reader.SummariesAsync(caller.HouseholdId, ids))
            .Where(s => (categoryId is null || s.CategoryId == categoryId) && (level is null || s.Level == level))
            .ToList();
    }

    public async Task<ProductDetail> GetAsync(PantryCaller caller, Guid id)
    {
        var summary = await m_reader.SummaryAsync(caller.HouseholdId, id);
        var product = await m_context.Products.AsNoTracking().SingleAsync(p => p.Id == id);
        var lots = await m_reader.LotsAsync(m_context.StockLots.Where(l => l.ProductId == id && l.Quantity > 0));
        var movements = await m_context.StockMovements
            .Where(m => m.Lot.ProductId == id)
            .OrderByDescending(m => m.CreatedAt)
            .ThenByDescending(m => m.Id)
            .Take(RecentMovements)
            .Select(m => new MovementResponse(
                m.Id, m.OperationId, m.LotId, m.Type, m.PackagesDelta, m.Reason, m.Source,
                m.ApiKey != null ? m.ApiKey.Name : m.User != null ? m.User.Name : null,
                m.CreatedAt,
                m_context.StockMovements.Any(r => r.RevertsOperationId == m.OperationId)))
            .ToListAsync();

        return new ProductDetail(summary, product.DefaultLocationId, product.Notes, lots,
            movements.Select(m => m with { PackagesDelta = PantryRules.Shown(m.PackagesDelta) }).ToList());
    }

    /// <summary>
    /// A product matches when every word of the query appears in its name or, failing that, in the text of a
    /// receipt line already linked to it. Accents and case do not matter.
    /// </summary>
    public async Task<List<ProductSearchResult>> SearchAsync(PantryCaller caller, SearchProductsRequest request)
    {
        if (request.Queries is null || request.Queries.Count is 0 or > MaxQueries)
            throw PantryException.Validation($"queries must have between 1 and {MaxQueries} items");
        var queries = request.Queries.Select(q => PantryRules.RequiredText(q, "queries", 300)).ToList();

        var products = (await m_reader.SummariesAsync(caller.HouseholdId))
            .Select(p => (Product: p, Name: PantryRules.Fold(p.Name)))
            .ToList();
        var receiptTexts = (await m_context.PurchaseLines
                .Where(l => l.Purchase.HouseholdId == caller.HouseholdId && l.Purchase.VoidedAt == null
                    && l.ProductId != null && l.Description != null)
                .Select(l => new { l.ProductId, l.Description })
                .Distinct()
                .ToListAsync())
            .ToLookup(l => l.ProductId!.Value, l => PantryRules.Fold(l.Description!));

        return queries.Select(query =>
        {
            var folded = PantryRules.Fold(query);
            var words = folded.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            bool Matches(string text) => words.All(text.Contains);

            var byName = products.Where(p => Matches(p.Name)).OrderByDescending(p => p.Name == folded);
            var byReceipt = products.Where(p => !Matches(p.Name) && receiptTexts[p.Product.Id].Any(Matches));
            return new ProductSearchResult(query,
            [
                .. byName.Select(p => new ProductMatchResult(p.Product, ProductMatch.Name)),
                .. byReceipt.Select(p => new ProductMatchResult(p.Product, ProductMatch.ReceiptText)),
            ]);
        }).ToList();
    }

    // ── Writes ────────────────────────────────────────────────────────

    public async Task<ProductSummary> CreateAsync(PantryCaller caller, CreateProductRequest request)
    {
        var product = await AddAsync(caller, request);
        await m_context.SaveChangesAsync();
        return await m_reader.SummaryAsync(caller.HouseholdId, product.Id);
    }

    /// <summary>Validates and tracks a new product. The caller saves it, alone or with its first lot.</summary>
    public async Task<Product> AddAsync(PantryCaller caller, CreateProductRequest request)
    {
        var name = PantryRules.RequiredText(request.Name, "name", 200);
        await CheckNameIsFreeAsync(caller, name, null);
        await CheckReferencesAsync(caller, request.CategoryId, request.DefaultLocationId);
        var (minQuantity, minUnit) = PantryRules.QuantityPair(
            request.MinQuantity, request.MinUnit, request.ContentUnit, "minQuantity", "minUnit");

        var now = Now;
        var product = new Product
        {
            Id = Guid.NewGuid(),
            HouseholdId = caller.HouseholdId,
            Name = name,
            NormalizedName = PantryRules.NormalizeName(name),
            ContentUnit = request.ContentUnit,
            MinQuantity = minQuantity,
            MinUnit = minUnit,
            CategoryId = request.CategoryId,
            DefaultLocationId = request.DefaultLocationId,
            Notes = PantryRules.OptionalText(request.Notes, "notes", 500),
            CreatedAt = now,
            UpdatedAt = now,
        };
        m_context.Products.Add(product);
        return product;
    }

    public async Task<ProductSummary> UpdateAsync(PantryCaller caller, Guid id, UpdateProductRequest request)
    {
        var product = await FindAsync(caller, id);

        if (request.Name.IsSet)
        {
            var name = PantryRules.RequiredText(request.Name.Value, "name", 200);
            await CheckNameIsFreeAsync(caller, name, id);
            product.Name = name;
            product.NormalizedName = PantryRules.NormalizeName(name);
        }
        if (request.MinQuantity.IsSet != request.MinUnit.IsSet)
            throw PantryException.Validation("minQuantity and minUnit go together");
        if (request.MinQuantity.IsSet)
            (product.MinQuantity, product.MinUnit) = PantryRules.QuantityPair(
                request.MinQuantity.Value, request.MinUnit.Value, product.ContentUnit, "minQuantity", "minUnit");

        await CheckReferencesAsync(caller, request.CategoryId.Value, request.DefaultLocationId.Value);
        if (request.CategoryId.IsSet) product.CategoryId = request.CategoryId.Value;
        if (request.DefaultLocationId.IsSet) product.DefaultLocationId = request.DefaultLocationId.Value;
        if (request.Notes.IsSet) product.Notes = PantryRules.OptionalText(request.Notes.Value, "notes", 500);

        product.UpdatedAt = Now;
        await m_context.SaveChangesAsync();
        return await m_reader.SummaryAsync(caller.HouseholdId, id);
    }

    public async Task DeleteAsync(PantryCaller caller, Guid id)
    {
        var product = await FindAsync(caller, id);
        if (await m_context.StockLots.AnyAsync(l => l.ProductId == id && l.Quantity > 0))
            throw PantryException.Conflict(PantryErrorCodes.ProductHasStock, $"'{product.Name}' still has stock", id);

        var now = Now;
        product.DeletedAt = now;
        product.UpdatedAt = now;
        var openItems = await m_context.ShoppingListItems
            .Where(i => i.ProductId == id && i.Status == ShoppingItemStatus.Open)
            .ToListAsync();
        foreach (var item in openItems)
        {
            item.Status = ShoppingItemStatus.Removed;
            item.UpdatedAt = now;
        }
        await m_context.SaveChangesAsync();
    }

    /// <summary>Restoring a product that is not deleted changes nothing.</summary>
    public async Task<ProductSummary> RestoreAsync(PantryCaller caller, Guid id)
    {
        var product = await m_context.Products
            .FirstOrDefaultAsync(p => p.Id == id && p.HouseholdId == caller.HouseholdId)
            ?? throw PantryException.NotFound("Product");
        if (product.DeletedAt is not null)
        {
            product.DeletedAt = null;
            product.UpdatedAt = Now;
            await m_context.SaveChangesAsync();
        }
        return await m_reader.SummaryAsync(caller.HouseholdId, id);
    }

    /// <summary>Tracked product of the household; deleted products count as not found.</summary>
    public async Task<Product> FindAsync(PantryCaller caller, Guid id) =>
        await m_context.Products.FirstOrDefaultAsync(
            p => p.Id == id && p.HouseholdId == caller.HouseholdId && p.DeletedAt == null)
        ?? throw PantryException.NotFound("Product");

    private async Task CheckNameIsFreeAsync(PantryCaller caller, string name, Guid? exceptId)
    {
        var normalized = PantryRules.NormalizeName(name);
        var existing = await m_context.Products.AsNoTracking().FirstOrDefaultAsync(
            p => p.HouseholdId == caller.HouseholdId && p.NormalizedName == normalized && p.Id != exceptId);
        if (existing is null)
            return;
        throw PantryException.Conflict(
            PantryErrorCodes.ProductExists,
            existing.DeletedAt is null
                ? $"Product '{existing.Name}' already exists"
                : $"Product '{existing.Name}' already exists but is deleted and has to be restored",
            existing.Id);
    }

    private async Task CheckReferencesAsync(PantryCaller caller, Guid? categoryId, Guid? locationId)
    {
        if (!await m_context.CategoryInHouseholdAsync(categoryId, caller.HouseholdId))
            throw PantryException.NotFound("Category");
        if (!await m_context.LocationInHouseholdAsync(locationId, caller.HouseholdId))
            throw PantryException.NotFound("Location");
    }
}
