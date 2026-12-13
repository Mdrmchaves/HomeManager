using HomeManager.Contracts.Pantry;

namespace HomeManager.Mcp.Tests;

internal static class Samples
{
    public static readonly Guid ProductId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid LotId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    public static readonly Guid OperationId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    public static readonly Guid ItemId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    public static readonly Guid DairyId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    public static readonly Guid FridgeId = Guid.Parse("66666666-6666-6666-6666-666666666666");

    public static readonly ProductSummary Milk = new(
        ProductId, "Leite", ContentUnit.Ml,
        TotalPackages: 1.5m, TotalContent: 1500, HasUnknownContent: false,
        MinQuantity: 3, MinUnit: QuantityUnit.Package, StockLevel.Low,
        ExpiryStatus.ExpiringSoon, new DateOnly(2026, 12, 20), new ToMinimum(2, 1000, null),
        DairyId, "Laticínios");

    public static readonly LotResponse MilkLot = new(
        LotId, ProductId, 1.5m, "caixa", 1000, ContentUnit.Ml, "Itambé", null, new DateOnly(2026, 12, 20), ExpiryStatus.ExpiringSoon,
        FridgeId, "Geladeira", LotStatus.Active, new DateOnly(2026, 12, 1), PurchaseId: null);

    public static readonly ShoppingItemResponse ListItem = new(
        ItemId, ProductId, "Leite", 2, QuantityUnit.Package, new ToMinimum(2, 1000, null), ContentUnit.Ml, "desnatado",
        ShoppingItemStatus.Open, ChangeSource.Agent, DateTime.UnixEpoch);

    public static readonly PurchaseDetail Purchase = new(
        new PurchaseSummary(Guid.NewGuid(), OperationId, new DateOnly(2026, 12, 13), "Skimo", 27.9m, "BRL", 1, ChangeSource.Agent, Voided: false),
        [
            new PurchaseLineResponse(Guid.NewGuid(), ProductId, "Sorvete", "SORV CREME 2L", 1, "pote", 2000, ContentUnit.Ml, "Kibon", 27.9m, 27.9m, LotId, ["expiresOn", "locationId"]),
        ]);

    public static readonly PantryLookups Lookups = new([new(DairyId, "Laticínios")], [new(FridgeId, "Geladeira")]);

    public static PantryResponse<T> Envelope<T>(T data) => new(true, "ok", data, DateTime.UnixEpoch);
}
