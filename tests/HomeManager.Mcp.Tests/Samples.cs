using HomeManager.Contracts.Pantry;

namespace HomeManager.Mcp.Tests;

internal static class Samples
{
    public static readonly ProductSummary Milk = new(
        Guid.Parse("11111111-1111-1111-1111-111111111111"), "Leite", ContentUnit.Ml,
        TotalPackages: 1.5m, TotalContent: 1500, HasUnknownContent: false,
        MinQuantity: 3, MinUnit: QuantityUnit.Package, StockLevel.Low,
        ExpiryStatus.ExpiringSoon, new DateOnly(2026, 12, 20), new ToMinimum(2, 1000, null),
        CategoryId: null, CategoryName: "Laticínios");

    public static PantryResponse<T> Envelope<T>(T data) => new(true, "ok", data, DateTime.UnixEpoch);
}
