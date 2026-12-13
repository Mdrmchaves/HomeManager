namespace HomeManager.API.Models.DTOs.Requests;

public record CreateApiKeyRequest(string Name, IReadOnlyList<string> Scopes, DateTimeOffset? ExpiresAt = null);
