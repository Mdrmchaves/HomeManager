namespace HomeManager.API.Tests;

/// <summary>Envelope of <c>ApiResponse&lt;T&gt;</c> as the test client reads it (JSON camelCase).</summary>
public sealed record ApiEnvelope<T>(bool Success, string Message, T? Data);

/// <summary>Minimal shape of an inventory item, as returned by /api/inventory.</summary>
public sealed record InventoryItemDto(Guid Id, Guid HouseholdId, string Name, Guid? LocationId, string? LocationName,
    Guid? CategoryId, string? Destination, string Status, DateTime? ResolvedAt);

/// <summary>Minimal shape of a paged response.</summary>
public sealed record PageDto<T>(List<T> Items, int Total, int Page, int PageSize, bool HasMore);

/// <summary>Shape of <c>/api/inventory/items/counts/by-location</c>.</summary>
public sealed record LocationCountDto(Guid? LocationId, string LocationName, string? Icon, int Count);

/// <summary>Shape of <c>/api/inventory/items/counts/by-destination</c>.</summary>
public sealed record DestinationCountDto(string? Destination, int Count);
