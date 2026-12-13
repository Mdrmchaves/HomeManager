using System.Text.Json.Serialization;

namespace HomeManager.Contracts.Pantry;

public sealed record SearchProductsRequest(IReadOnlyList<string> Queries);

public sealed record CreateProductRequest(
    string Name,
    ContentUnit ContentUnit,
    decimal? MinQuantity = null,
    QuantityUnit? MinUnit = null,
    Guid? CategoryId = null,
    Guid? DefaultLocationId = null,
    string? Notes = null);

/// <summary>ContentUnit is fixed once the product exists. MinQuantity and MinUnit are set or cleared together.</summary>
public sealed record UpdateProductRequest
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Optional<string> Name { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Optional<decimal?> MinQuantity { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Optional<QuantityUnit?> MinUnit { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Optional<Guid?> CategoryId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Optional<Guid?> DefaultLocationId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Optional<string> Notes { get; init; }
}

/// <summary>Physical packages entering the pantry. Quantity is the number of packages.</summary>
public sealed record PackageDetails(
    decimal Quantity,
    string? PackageType = null,
    decimal? PackageContent = null,
    QuantityUnit? PackageContentUnit = null,
    string? Brand = null,
    string? Barcode = null,
    DateOnly? ExpiresOn = null,
    Guid? LocationId = null);

/// <summary>Stock that did not come from a purchase. Exactly one of ProductId and NewProduct.</summary>
public sealed record AddStockRequest(
    PackageDetails Package,
    Guid? ProductId = null,
    CreateProductRequest? NewProduct = null,
    string? Reason = null,
    bool Force = false);

/// <summary>Exactly one of ProductId (first to expire goes first) and LotId.</summary>
public sealed record RemoveStockRequest(
    decimal Quantity,
    QuantityUnit Unit,
    Guid? ProductId = null,
    Guid? LotId = null,
    string? Reason = null,
    bool Force = false);

/// <summary>Corrects a lot. Changing Quantity (packages left) records an adjust movement.</summary>
public sealed record UpdateLotRequest
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Optional<decimal> Quantity { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Optional<DateOnly?> ExpiresOn { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Optional<Guid?> LocationId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Optional<string> Brand { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Optional<string> PackageType { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Optional<decimal?> PackageContent { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Optional<QuantityUnit?> PackageContentUnit { get; init; }
    public string? Reason { get; init; }
}

public sealed record RegisterPurchaseRequest(
    DateOnly PurchasedOn,
    IReadOnlyList<PurchaseLineRequest> Lines,
    string? StoreName = null,
    decimal? TotalAmount = null,
    string? Currency = null,
    string? ReceiptKey = null,
    IReadOnlyList<Guid>? CloseShoppingItemIds = null,
    bool Force = false);

/// <summary>
/// ProductId or NewProduct puts the line into stock. With neither, the line is only recorded as bought
/// and Description is required.
/// </summary>
public sealed record PurchaseLineRequest(
    PackageDetails Package,
    Guid? ProductId = null,
    CreateProductRequest? NewProduct = null,
    string? Description = null,
    decimal? UnitPrice = null,
    decimal? TotalPrice = null);

/// <summary>Exactly one of ProductId and Text. RequestedQuantity and RequestedUnit go together.</summary>
public sealed record AddShoppingItemRequest(
    Guid? ProductId = null,
    string? Text = null,
    decimal? RequestedQuantity = null,
    QuantityUnit? RequestedUnit = null,
    string? Note = null);

public sealed record UpdateShoppingItemRequest
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Optional<decimal?> RequestedQuantity { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Optional<QuantityUnit?> RequestedUnit { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Optional<string> Note { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Optional<ShoppingItemStatus> Status { get; init; }
}
