using HomeManager.API.Data;
using HomeManager.API.Models.Pantry;
using HomeManager.API.Services.Authorization;
using HomeManager.Contracts.Pantry;
using Microsoft.EntityFrameworkCore;

namespace HomeManager.API.Services.Pantry;

public class PantryStockService
{
    private const int MaxExpiringDays = 365;

    private readonly ApplicationDbContext m_context;
    private readonly PantryReader m_reader;
    private readonly PantryLedger m_ledger;
    private readonly PantryProductService m_products;

    public PantryStockService(
        ApplicationDbContext context, PantryReader reader, PantryLedger ledger, PantryProductService products)
    {
        m_context = context;
        m_reader = reader;
        m_ledger = ledger;
        m_products = products;
    }

    public async Task<PantryAlerts> AlertsAsync(PantryCaller caller, int expiringWithinDays)
    {
        if (expiringWithinDays is < 0 or > MaxExpiringDays)
            throw PantryException.Validation($"expiringWithinDays must be between 0 and {MaxExpiringDays}");

        var products = await m_reader.SummariesAsync(caller.HouseholdId, null, expiringWithinDays);
        var limit = m_reader.Today.AddDays(expiringWithinDays);
        var lots = await m_reader.LotsAsync(
            m_context.StockLots.Where(l =>
                l.HouseholdId == caller.HouseholdId && l.Quantity > 0 && l.ExpiresOn <= limit),
            expiringWithinDays);
        var names = products.ToDictionary(p => p.Id, p => p.Name);

        return new PantryAlerts(
            products.Where(p => p.Level == StockLevel.Out).ToList(),
            products.Where(p => p.Level == StockLevel.Low).ToList(),
            Expiring(ExpiryStatus.Expired),
            Expiring(ExpiryStatus.ExpiringSoon));

        List<ExpiringLot> Expiring(ExpiryStatus status) =>
            lots.Where(l => l.Expiry == status).Select(l => new ExpiringLot(names[l.ProductId], l)).ToList();
    }

    public async Task<StockOperationResponse> AddAsync(PantryCaller caller, AddStockRequest request)
    {
        if (request.Package is null)
            throw PantryException.Validation("package is required");
        if (request.ProductId is null == request.NewProduct is null)
            throw PantryException.Validation("Send exactly one of productId and newProduct");

        var product = request.NewProduct is not null
            ? await m_products.AddAsync(caller, request.NewProduct)
            : await m_products.FindAsync(caller, request.ProductId!.Value);
        var operation = m_ledger.Begin(caller, MovementType.Add, request.Reason);
        var lot = await m_ledger.AddLotAsync(operation, product, request.Package, m_reader.Today, request.Force);
        await m_context.SaveChangesAsync();
        return await ToResponseAsync(operation, product.Id, [lot.Id]);
    }

    /// <summary>Consume or discard, from one lot or from the product's lots, first to expire first.</summary>
    public async Task<StockOperationResponse> RemoveAsync(PantryCaller caller, MovementType type, RemoveStockRequest request)
    {
        var requested = PantryRules.Quantity(request.Quantity, "quantity");
        if (request.ProductId is null == request.LotId is null)
            throw PantryException.Validation("Send exactly one of productId and lotId");

        Product product;
        List<StockLot> lots;
        if (request.LotId is { } lotId)
        {
            var lot = await FindLotAsync(caller, lotId);
            product = lot.Product;
            lots = lot.Quantity > 0 ? [lot] : [];
        }
        else
        {
            product = await m_products.FindAsync(caller, request.ProductId!.Value);
            lots = await PantryReader.FirstOutOrder(
                m_context.StockLots.Where(l => l.ProductId == product.Id && l.Quantity > 0)).ToListAsync();
        }

        var inPackages = request.Unit == QuantityUnit.Package;
        if (!inPackages)
            requested = PantryRules.ToContent(requested, request.Unit, product.ContentUnit);

        var operation = m_ledger.Begin(caller, type, request.Reason);
        var affected = new List<Guid>();
        var remaining = requested;
        foreach (var lot in lots)
        {
            if (PantryRules.IsNegligible(remaining))
                break;

            // Size of one package in the unit being removed.
            var size = inPackages ? 1 : lot.PackageContent ?? throw PantryException.Conflict(
                PantryErrorCodes.UnknownPackageContent,
                $"A lot of '{product.Name}' has no package content, so it cannot be removed in "
                + $"'{PantryRules.Name(request.Unit)}'. Use 'package' or pick another lot");
            var available = lot.Quantity * size;
            var empties = PantryRules.IsNegligible(available - remaining);

            m_ledger.Move(operation, lot, -(empties ? lot.Quantity : Math.Round(remaining / size, 12)));
            affected.Add(lot.Id);
            remaining -= available;
        }

        if (!PantryRules.IsNegligible(remaining))
        {
            var unit = PantryRules.Name(inPackages ? QuantityUnit.Package : product.ContentUnit.AsQuantityUnit());
            throw PantryException.Conflict(PantryErrorCodes.InsufficientStock, FormattableString.Invariant(
                $"Not enough '{product.Name}': requested {PantryRules.Shown(requested)} {unit}, available {PantryRules.Shown(requested - remaining)} {unit}"));
        }

        await m_context.SaveChangesAsync();
        return await ToResponseAsync(operation, product.Id, affected);
    }

    public async Task<UpdateLotResponse> UpdateLotAsync(PantryCaller caller, Guid id, UpdateLotRequest request)
    {
        var lot = await FindLotAsync(caller, id);
        var operation = m_ledger.Begin(caller, MovementType.Adjust, request.Reason);

        if (request.ExpiresOn.IsSet) lot.ExpiresOn = request.ExpiresOn.Value;
        if (request.Brand.IsSet) lot.Brand = PantryRules.OptionalText(request.Brand.Value, "brand", 100);
        if (request.PackageType.IsSet) lot.PackageType = PantryRules.OptionalText(request.PackageType.Value, "packageType", 50);
        if (request.PackageContentUnit.IsSet && request.PackageContent.Value is null)
            throw PantryException.Validation("packageContentUnit needs packageContent");
        if (request.PackageContent.IsSet)
            lot.PackageContent = PantryRules.PackageContent(
                request.PackageContent.Value, request.PackageContentUnit.Value, lot.Product.ContentUnit);
        if (request.LocationId.IsSet)
        {
            if (!await m_context.LocationInHouseholdAsync(request.LocationId.Value, caller.HouseholdId))
                throw PantryException.NotFound("Location");
            lot.LocationId = request.LocationId.Value;
        }

        var adjusted = false;
        if (request.Quantity.IsSet)
        {
            var quantity = PantryRules.Quantity(request.Quantity.Value, "quantity", allowZero: true);
            // Sending back the quantity shown is not a change, even if the stored one has more decimals.
            adjusted = quantity == 0 ? lot.Quantity > 0 : quantity != PantryRules.Shown(lot.Quantity);
            if (adjusted)
                m_ledger.Move(operation, lot, quantity - lot.Quantity);
        }

        await m_context.SaveChangesAsync();
        return new UpdateLotResponse((await LotsAsync([id])).Single(), adjusted ? operation.Id : null);
    }

    public async Task<RevertResponse> RevertAsync(PantryCaller caller, Guid operationId)
    {
        var movements = await m_context.StockMovements
            .Include(m => m.Lot).ThenInclude(l => l.Product)
            .Where(m => m.HouseholdId == caller.HouseholdId && m.OperationId == operationId)
            .ToListAsync();
        var purchase = await m_context.Purchases.FirstOrDefaultAsync(p => p.HouseholdId == caller.HouseholdId
            && (p.OperationId == operationId || p.VoidOperationId == operationId));
        if (movements.Count == 0 && purchase is null)
            throw PantryException.NotFound("Operation");

        if (movements.Any(m => m.Type == MovementType.Revert) || purchase?.VoidOperationId == operationId)
            throw PantryException.Conflict(PantryErrorCodes.NotRevertible, "An undo cannot be undone");
        if (purchase?.VoidedAt is not null
            || await m_context.StockMovements.AnyAsync(m => m.RevertsOperationId == operationId))
            throw PantryException.Conflict(PantryErrorCodes.AlreadyReverted, "This operation was already undone");

        var operation = m_ledger.Begin(caller, MovementType.Revert) with { RevertsOperationId = operationId };
        if (purchase is not null)
            await VoidPurchaseAsync(purchase, operation);

        foreach (var movement in movements)
        {
            var lot = movement.Lot;
            if (lot.Quantity < movement.PackagesDelta)
                throw PantryException.Conflict(PantryErrorCodes.NotRevertible,
                    $"Part of this stock of '{lot.Product.Name}' was already used, so the operation cannot be undone");
            if (lot.Product.DeletedAt is not null)
                throw PantryException.Conflict(PantryErrorCodes.NotRevertible,
                    $"Product '{lot.Product.Name}' is deleted. Restore it before undoing this operation", lot.ProductId);
            m_ledger.Move(operation, lot, -movement.PackagesDelta);
        }

        await m_context.SaveChangesAsync();
        var productIds = movements.Select(m => m.Lot.ProductId).Distinct().ToList();
        return new RevertResponse(operation.Id, operationId, await m_reader.SummariesAsync(caller.HouseholdId, productIds));
    }

    /// <summary>Voids the purchase and reopens the shopping items it closed. The movements are reverted by the caller.</summary>
    private async Task VoidPurchaseAsync(Purchase purchase, PantryOperation operation)
    {
        var used = await m_context.StockMovements.AnyAsync(m =>
            m.Lot.PurchaseId == purchase.Id
            && m.OperationId != purchase.OperationId
            && m.Type != MovementType.Revert
            && !m_context.StockMovements.Any(r => r.RevertsOperationId == m.OperationId));
        if (used)
            throw PantryException.Conflict(PantryErrorCodes.NotRevertible,
                "Stock from this purchase was already changed. Undo those operations first");

        purchase.VoidedAt = operation.At;
        purchase.VoidOperationId = operation.Id;

        var toReopen = await m_context.ShoppingListItems
            .Where(i => i.ClosedByPurchaseId == purchase.Id)
            .Where(i => i.ProductId == null
                || (i.Product!.DeletedAt == null && !m_context.ShoppingListItems.Any(
                    other => other.ProductId == i.ProductId && other.Status == ShoppingItemStatus.Open)))
            .ToListAsync();
        foreach (var item in toReopen)
        {
            item.Status = ShoppingItemStatus.Open;
            item.ClosedByPurchaseId = null;
            item.UpdatedAt = operation.At;
        }
    }

    /// <summary>Tracked lot with its product; lots of a deleted product count as not found.</summary>
    private async Task<StockLot> FindLotAsync(PantryCaller caller, Guid id) =>
        await m_context.StockLots.Include(l => l.Product).FirstOrDefaultAsync(
            l => l.Id == id && l.HouseholdId == caller.HouseholdId && l.Product.DeletedAt == null)
        ?? throw PantryException.NotFound("Lot");

    private Task<List<LotResponse>> LotsAsync(List<Guid> ids) =>
        m_reader.LotsAsync(m_context.StockLots.Where(l => ids.Contains(l.Id)));

    private async Task<StockOperationResponse> ToResponseAsync(PantryOperation operation, Guid productId, List<Guid> lotIds) =>
        new(operation.Id, await m_reader.SummaryAsync(operation.Caller.HouseholdId, productId), await LotsAsync(lotIds));
}
