namespace HomeManager.Contracts.Pantry;

/// <param name="TotalPackages">Packages left across active lots; 0.5 is half a package.</param>
/// <param name="TotalContent">Content left in ContentUnit, counting only lots whose package content is known.</param>
/// <param name="HasUnknownContent">True when some active lot has no package content, so TotalContent is partial.</param>
/// <param name="ToMinimum">What to buy to get back to the minimum; null when there is no minimum or it is met.</param>
public sealed record ProductSummary(
    Guid Id,
    string Name,
    ContentUnit ContentUnit,
    decimal TotalPackages,
    decimal TotalContent,
    bool HasUnknownContent,
    decimal? MinQuantity,
    QuantityUnit? MinUnit,
    StockLevel Level,
    ExpiryStatus Expiry,
    DateOnly? NextExpiresOn,
    ToMinimum? ToMinimum,
    Guid? CategoryId,
    string? CategoryName);

/// <param name="Packages">Packages to buy, rounded up. Null when the minimum is in content and no package size is known.</param>
/// <param name="PackageContent">Size of the package assumed for Packages (last one that entered stock).</param>
/// <param name="MissingContent">Content missing, when the minimum is in content.</param>
public sealed record ToMinimum(int? Packages, decimal? PackageContent, decimal? MissingContent);

public sealed record ProductDetail(
    ProductSummary Summary,
    Guid? DefaultLocationId,
    string? Notes,
    IReadOnlyList<LotResponse> Lots,
    IReadOnlyList<MovementResponse> RecentMovements);

public sealed record ProductSearchResult(string Query, IReadOnlyList<ProductMatchResult> Matches);

public sealed record ProductMatchResult(ProductSummary Product, ProductMatch MatchedBy);

public sealed record LotResponse(
    Guid Id,
    Guid ProductId,
    decimal Quantity,
    string? PackageType,
    decimal? PackageContent,
    ContentUnit ContentUnit,
    string? Brand,
    string? Barcode,
    DateOnly? ExpiresOn,
    ExpiryStatus Expiry,
    Guid? LocationId,
    string? LocationName,
    LotStatus Status,
    DateOnly EnteredOn,
    Guid? PurchaseId);

public sealed record MovementResponse(
    Guid Id,
    Guid OperationId,
    Guid LotId,
    MovementType Type,
    decimal PackagesDelta,
    string? Reason,
    ChangeSource Source,
    string? ActorName,
    DateTime CreatedAt,
    bool Reverted);

/// <summary>Result of a stock change. OperationId is what gets passed to the revert endpoint.</summary>
public sealed record StockOperationResponse(
    Guid OperationId,
    ProductSummary Product,
    IReadOnlyList<LotResponse> AffectedLots);

public sealed record RevertResponse(Guid OperationId, Guid RevertedOperationId, IReadOnlyList<ProductSummary> Products);

/// <param name="OperationId">Set only when Quantity changed.</param>
public sealed record UpdateLotResponse(LotResponse Lot, Guid? OperationId);

/// <summary>A product can appear in more than one list.</summary>
public sealed record PantryAlerts(
    IReadOnlyList<ProductSummary> Out,
    IReadOnlyList<ProductSummary> Low,
    IReadOnlyList<ExpiringLot> Expired,
    IReadOnlyList<ExpiringLot> ExpiringSoon);

public sealed record ExpiringLot(string ProductName, LotResponse Lot);

/// <param name="Items">Open items somebody asked for.</param>
/// <param name="Suggestions">Products below the minimum that are not in Items. Computed on read, never stored.</param>
public sealed record ShoppingList(
    IReadOnlyList<ShoppingItemResponse> Items,
    IReadOnlyList<ProductSummary> Suggestions);

public sealed record ShoppingItemResponse(
    Guid Id,
    Guid? ProductId,
    string Name,
    decimal? RequestedQuantity,
    QuantityUnit? RequestedUnit,
    ToMinimum? ToMinimum,
    ContentUnit? ContentUnit,
    string? Note,
    ShoppingItemStatus Status,
    ChangeSource Source,
    DateTime CreatedAt);

public sealed record PurchaseSummary(
    Guid Id,
    Guid OperationId,
    DateOnly PurchasedOn,
    string? StoreName,
    decimal? TotalAmount,
    string Currency,
    int LineCount,
    ChangeSource Source,
    bool Voided);

public sealed record PurchaseDetail(PurchaseSummary Summary, IReadOnlyList<PurchaseLineResponse> Lines);

/// <param name="ContentUnit">The product's unit; null when the line did not enter stock.</param>
/// <param name="MissingFields">camelCase names of lot fields still unknown: expiresOn, packageContent, locationId. All can be set with PATCH /lots/{id}. Empty when the line did not enter stock.</param>
public sealed record PurchaseLineResponse(
    Guid Id,
    Guid? ProductId,
    string Name,
    string? Description,
    decimal Quantity,
    string? PackageType,
    decimal? PackageContent,
    ContentUnit? ContentUnit,
    string? Brand,
    decimal? UnitPrice,
    decimal? TotalPrice,
    Guid? LotId,
    IReadOnlyList<string> MissingFields);

/// <summary>Household categories (type "despensa") and locations, to turn names into ids.</summary>
public sealed record PantryLookups(IReadOnlyList<LookupItem> Categories, IReadOnlyList<LookupItem> Locations);

public sealed record LookupItem(Guid Id, string Name);
