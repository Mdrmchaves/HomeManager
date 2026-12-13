namespace HomeManager.Contracts.Pantry;

public static class PantryApi
{
    public const string BasePath = "/api/pantry";

    public const string ApiKeyHeader = "X-Api-Key";
    public const string IdempotencyKeyHeader = "Idempotency-Key";
    public const string IdempotencyReplayedHeader = "Idempotency-Replayed";

    public const string ReadScope = "pantry:read";
    public const string WriteScope = "pantry:write";
}

/// <summary>Values of <see cref="PantryError.Code"/>.</summary>
public static class PantryErrorCodes
{
    public const string Validation = "validation";
    public const string NotFound = "not_found";
    public const string IncompatibleUnit = "incompatible_unit";
    public const string ProductExists = "product_exists";
    public const string ProductHasStock = "product_has_stock";
    public const string InsufficientStock = "insufficient_stock";
    public const string UnknownPackageContent = "unknown_package_content";
    public const string ExpiredOnEntry = "expired_on_entry";
    public const string PossibleDuplicate = "possible_duplicate";
    public const string ReceiptAlreadyImported = "receipt_already_imported";
    public const string IdempotencyKeyReused = "idempotency_key_reused";
    public const string AlreadyReverted = "already_reverted";
    public const string NotRevertible = "not_revertible";
    public const string AlreadyOnList = "already_on_list";
}

/// <summary>Success body. Same JSON shape as the envelope used by the rest of the API.</summary>
public sealed record PantryResponse<T>(bool Success, string Message, T Data, DateTime Timestamp);

/// <summary>Body of 400, 404 and 409 produced by pantry rules.</summary>
/// <param name="ExistingId">The resource the request collided with, when there is one.</param>
public sealed record PantryError(bool Success, string Code, string Message, Guid? ExistingId, DateTime Timestamp);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);
