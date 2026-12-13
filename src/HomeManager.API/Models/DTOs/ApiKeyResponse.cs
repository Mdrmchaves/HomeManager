namespace HomeManager.API.Models.DTOs;

public record ApiKeyResponse(
    Guid Id,
    string Name,
    string Prefix,
    IReadOnlyList<string> Scopes,
    DateTime CreatedAt,
    DateTime? LastUsedAt,
    DateTime? ExpiresAt,
    DateTime? RevokedAt);

/// <param name="Key">The full key. Returned only on creation; it cannot be recovered later.</param>
public record CreatedApiKeyResponse(
    Guid Id,
    string Key,
    string Name,
    string Prefix,
    IReadOnlyList<string> Scopes,
    DateTime? ExpiresAt);
