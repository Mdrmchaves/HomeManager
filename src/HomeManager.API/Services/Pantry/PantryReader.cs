using HomeManager.API.Data;
using HomeManager.API.Models.Pantry;
using HomeManager.Contracts.Pantry;
using Microsoft.EntityFrameworkCore;

namespace HomeManager.API.Services.Pantry;

/// <summary>Builds the contract's product, lot and purchase views, for the reads and for the response of every write.</summary>
public class PantryReader
{
    private static readonly TimeSpan s_householdOffset = TimeSpan.FromHours(-3);

    private readonly ApplicationDbContext m_context;
    private readonly TimeProvider m_timeProvider;

    public PantryReader(ApplicationDbContext context, TimeProvider timeProvider)
    {
        m_context = context;
        m_timeProvider = timeProvider;
    }

    /// <summary>Today in UTC-3, as in TaskService.</summary>
    public DateOnly Today => DateOnly.FromDateTime(m_timeProvider.GetUtcNow().UtcDateTime + s_householdOffset);

    /// <param name="productIds">Null for every product of the household. Deleted products are left out.</param>
    public async Task<List<ProductSummary>> SummariesAsync(
        Guid householdId, IReadOnlyCollection<Guid>? productIds = null, int expiringDays = PantryRules.DefaultExpiringDays)
    {
        var products = m_context.Products.AsNoTracking().Where(p => p.HouseholdId == householdId && p.DeletedAt == null);
        if (productIds is not null)
            products = products.Where(p => productIds.Contains(p.Id));

        var rows = await products
            .OrderBy(p => p.Name)
            .ThenBy(p => p.Id)
            .Select(p => new
            {
                Product = p,
                CategoryName = p.Category == null ? null : p.Category.Name,
                Lots = m_context.StockLots
                    .Where(l => l.ProductId == p.Id && l.Quantity > 0)
                    .Select(l => new { l.Quantity, l.PackageContent, l.ExpiresOn })
                    .ToList(),
                // Entries that were undone do not count as the last package.
                LastPackageContent = m_context.StockMovements
                    .Where(m => m.Lot.ProductId == p.Id
                        && m.Lot.PackageContent != null
                        && (m.Type == MovementType.Add || m.Type == MovementType.Purchase)
                        && !m_context.StockMovements.Any(r => r.RevertsOperationId == m.OperationId))
                    .OrderByDescending(m => m.Lot.EnteredOn)
                    .ThenByDescending(m => m.CreatedAt)
                    .ThenByDescending(m => m.Id)
                    .Select(m => m.Lot.PackageContent)
                    .FirstOrDefault(),
            })
            .ToListAsync();

        var today = Today;
        return rows.Select(row =>
        {
            var product = row.Product;
            var packages = PantryRules.Shown(row.Lots.Sum(l => l.Quantity));
            var content = PantryRules.Shown(row.Lots.Sum(l => l.Quantity * (l.PackageContent ?? 0)));
            var toMinimum = PantryRules.MissingToMinimum(
                product.MinQuantity, product.MinUnit, packages, content, Shown(row.LastPackageContent));
            var nextExpiresOn = row.Lots.Min(l => l.ExpiresOn);

            return new ProductSummary(
                product.Id, product.Name, product.ContentUnit, packages, content,
                row.Lots.Any(l => l.PackageContent is null),
                Shown(product.MinQuantity), product.MinUnit,
                row.Lots.Count == 0 ? StockLevel.Out : toMinimum is null ? StockLevel.Ok : StockLevel.Low,
                PantryRules.Expiry(nextExpiresOn, today, expiringDays),
                nextExpiresOn, toMinimum, product.CategoryId, row.CategoryName);
        }).ToList();
    }

    public async Task<ProductSummary> SummaryAsync(Guid householdId, Guid productId) =>
        (await SummariesAsync(householdId, [productId])).SingleOrDefault() ?? throw PantryException.NotFound("Product");

    /// <summary>Lots in the order they would be consumed.</summary>
    public async Task<List<LotResponse>> LotsAsync(
        IQueryable<StockLot> lots, int expiringDays = PantryRules.DefaultExpiringDays)
    {
        var today = Today;
        var rows = await FirstOutOrder(lots.AsNoTracking().Include(l => l.Location).Include(l => l.Product)).ToListAsync();
        return rows.Select(l => new LotResponse(
            l.Id, l.ProductId, PantryRules.Shown(l.Quantity), l.PackageType, Shown(l.PackageContent), l.Product.ContentUnit,
            l.Brand, l.Barcode, l.ExpiresOn, PantryRules.Expiry(l.ExpiresOn, today, expiringDays), l.LocationId, l.Location?.Name,
            l.Quantity > 0 ? LotStatus.Active : LotStatus.Depleted, l.EnteredOn, l.PurchaseId)).ToList();
    }

    /// <summary>First to expire goes first; lots without a date come last, oldest entry first.</summary>
    public static IQueryable<StockLot> FirstOutOrder(IQueryable<StockLot> lots) =>
        lots.OrderBy(l => l.ExpiresOn == null)
            .ThenBy(l => l.ExpiresOn)
            .ThenBy(l => l.EnteredOn)
            .ThenBy(l => l.CreatedAt)
            .ThenBy(l => l.Id);

    public async Task<List<PurchaseDetail>> PurchasesAsync(IQueryable<Purchase> purchases)
    {
        var rows = await purchases.AsNoTracking()
            .Include(p => p.Lines).ThenInclude(l => l.Product)
            .Include(p => p.Lines).ThenInclude(l => l.Lot)
            .ToListAsync();
        return rows.Select(p => new PurchaseDetail(
            new PurchaseSummary(p.Id, p.OperationId, p.PurchasedOn, p.StoreName, p.TotalAmount, p.Currency,
                p.Lines.Count, p.Source, p.VoidedAt is not null),
            p.Lines.OrderBy(l => l.Position).Select(ToResponse).ToList())).ToList();
    }

    /// <summary>The line as recorded. The lot only fills in what was unknown and says what is still missing.</summary>
    private static PurchaseLineResponse ToResponse(PurchaseLine line)
    {
        var missing = new List<string>();
        if (line.Lot is { } lot)
        {
            if (lot.ExpiresOn is null) missing.Add("expiresOn");
            if (lot.PackageContent is null) missing.Add("packageContent");
            if (lot.LocationId is null) missing.Add("locationId");
        }

        return new PurchaseLineResponse(
            line.Id, line.ProductId, line.Product?.Name ?? line.Description!, line.Description,
            PantryRules.Shown(line.Quantity), line.PackageType,
            Shown(line.PackageContent ?? line.Lot?.PackageContent), line.Product?.ContentUnit, line.Brand, line.UnitPrice, line.TotalPrice, line.LotId, missing);
    }

    private static decimal? Shown(decimal? value) => value is null ? null : PantryRules.Shown(value.Value);
}
