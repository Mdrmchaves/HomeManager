using HomeManager.API.Models;
using HomeManager.API.Models.DTOs;
using HomeManager.API.Models.DTOs.Requests;

namespace HomeManager.API.Services.ApiKeys;

public interface IApiKeyService
{
    Task<ApiResponse<CreatedApiKeyResponse>> CreateAsync(Guid householdId, CreateApiKeyRequest request, Guid userId);
    Task<ApiResponse<List<ApiKeyResponse>>> ListAsync(Guid householdId, Guid userId);
    Task<ApiResponse<bool>> RevokeAsync(Guid householdId, Guid keyId, Guid userId);
}
