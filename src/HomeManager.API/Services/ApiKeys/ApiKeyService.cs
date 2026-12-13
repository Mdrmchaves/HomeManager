using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using HomeManager.API.Data;
using HomeManager.API.Models;
using HomeManager.API.Models.DTOs;
using HomeManager.API.Models.DTOs.Requests;
using HomeManager.API.Models.Shared;
using Microsoft.EntityFrameworkCore;

namespace HomeManager.API.Services.ApiKeys;

public class ApiKeyService : IApiKeyService
{
    private const string KeyPrefix = "hm_";
    private const int VisibleLength = 10;

    private readonly ApplicationDbContext m_context;
    private readonly TimeProvider m_timeProvider;

    public ApiKeyService(ApplicationDbContext context, TimeProvider timeProvider)
    {
        m_context = context;
        m_timeProvider = timeProvider;
    }

    public static string Hash(string key) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    public async Task<ApiResponse<CreatedApiKeyResponse>> CreateAsync(
        Guid householdId, CreateApiKeyRequest request, Guid userId)
    {
        if (await OwnerErrorAsync(householdId, userId) is { } error)
            return ApiResponse<CreatedApiKeyResponse>.ErrorResponse(error.Code, error.Message);

        var key = KeyPrefix + Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var entity = new ApiKey
        {
            Id = Guid.NewGuid(),
            HouseholdId = householdId,
            Name = request.Name.Trim(),
            Prefix = key[..VisibleLength],
            KeyHash = Hash(key),
            Scopes = request.Scopes.Distinct().ToArray(),
            CreatedBy = userId,
            CreatedAt = m_timeProvider.GetUtcNow().UtcDateTime,
            ExpiresAt = request.ExpiresAt?.UtcDateTime,
        };
        m_context.ApiKeys.Add(entity);
        await m_context.SaveChangesAsync();

        return ApiResponse<CreatedApiKeyResponse>.SuccessResponse(
            new CreatedApiKeyResponse(entity.Id, key, entity.Name, entity.Prefix, entity.Scopes, entity.ExpiresAt),
            "API key created");
    }

    public async Task<ApiResponse<List<ApiKeyResponse>>> ListAsync(Guid householdId, Guid userId)
    {
        if (await OwnerErrorAsync(householdId, userId) is { } error)
            return ApiResponse<List<ApiKeyResponse>>.ErrorResponse(error.Code, error.Message);

        var keys = await m_context.ApiKeys
            .Where(k => k.HouseholdId == householdId)
            .OrderByDescending(k => k.CreatedAt)
            .Select(k => new ApiKeyResponse(
                k.Id, k.Name, k.Prefix, k.Scopes, k.CreatedAt, k.LastUsedAt, k.ExpiresAt, k.RevokedAt))
            .ToListAsync();
        return ApiResponse<List<ApiKeyResponse>>.SuccessResponse(keys);
    }

    public async Task<ApiResponse<bool>> RevokeAsync(Guid householdId, Guid keyId, Guid userId)
    {
        if (await OwnerErrorAsync(householdId, userId) is { } error)
            return ApiResponse<bool>.ErrorResponse(error.Code, error.Message);

        var key = await m_context.ApiKeys.FirstOrDefaultAsync(k => k.Id == keyId && k.HouseholdId == householdId);
        if (key is null)
            return ApiResponse<bool>.ErrorResponse(ApiErrorCode.NotFound, "API key not found");

        // Revoking twice keeps the original date.
        key.RevokedAt ??= m_timeProvider.GetUtcNow().UtcDateTime;
        await m_context.SaveChangesAsync();
        return ApiResponse<bool>.SuccessResponse(true, "API key revoked");
    }

    /// <summary>Null when the user owns the household; outsiders cannot tell whether it exists.</summary>
    private async Task<(ApiErrorCode Code, string Message)?> OwnerErrorAsync(Guid householdId, Guid userId)
    {
        var role = await m_context.HouseholdUsers
            .Where(hu => hu.HouseholdId == householdId && hu.UserId == userId)
            .Select(hu => hu.Role)
            .FirstOrDefaultAsync();

        return role switch
        {
            null => (ApiErrorCode.NotFound, "Household not found"),
            "owner" => null,
            _ => (ApiErrorCode.Forbidden, "Only the owner can manage API keys"),
        };
    }
}
