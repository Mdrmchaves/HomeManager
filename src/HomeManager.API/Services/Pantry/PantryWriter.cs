using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HomeManager.API.Data;
using HomeManager.API.Models.Pantry;
using HomeManager.Contracts.Pantry;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HomeManager.API.Services.Pantry;

/// <param name="Endpoint">Method and path, resource ids included.</param>
/// <param name="WithoutForce">The body with force off, on the endpoints that refuse suspicious repetitions; null on the others.</param>
public sealed record PantryWrite(
    string Endpoint, string? IdempotencyKey, object? Body, object? WithoutForce, bool Force, int StatusCode);

public sealed record PantryWriteResult(int StatusCode, string? Body, bool Replayed);

/// <summary>
/// Runs a pantry write in one transaction that holds a lock on the household, so writes of the same household
/// never overlap. Stock, uniqueness and repetition checks rely on that. The lock is "no key update": it does not
/// block other modules inserting rows that reference the household.
/// </summary>
public class PantryWriter
{
    private const int MaxKeyLength = 200;
    private static readonly TimeSpan s_repetitionWindow = TimeSpan.FromMinutes(2);

    private readonly ApplicationDbContext m_context;
    private readonly TimeProvider m_timeProvider;
    private readonly JsonSerializerOptions m_json;

    public PantryWriter(ApplicationDbContext context, TimeProvider timeProvider, IOptions<JsonOptions> json)
    {
        m_context = context;
        m_timeProvider = timeProvider;
        m_json = json.Value.JsonSerializerOptions;
    }

    /// <param name="action">Applies the change and returns the response body, or null when there is none.</param>
    public async Task<PantryWriteResult> ExecuteAsync(PantryCaller caller, PantryWrite write, Func<Task<object?>> action)
    {
        var key = PantryRules.OptionalText(write.IdempotencyKey, PantryApi.IdempotencyKeyHeader, MaxKeyLength);
        if (key is null && caller.ApiKeyId is not null)
            throw PantryException.Validation($"{PantryApi.IdempotencyKeyHeader} is required with an API key");

        var requestHash = Hash(write.Endpoint, write.Body);
        var duplicateHash = write.WithoutForce is null ? null : Hash(write.Endpoint, write.WithoutForce);

        await using var transaction = await m_context.Database.BeginTransactionAsync();
        await m_context.Database.ExecuteSqlAsync(
            $"select id from shared.households where id = {caller.HouseholdId} for no key update");

        var records = m_context.IdempotencyRecords.AsNoTracking().Where(r => r.HouseholdId == caller.HouseholdId);
        if (key is not null && await records.FirstOrDefaultAsync(r => r.IdempotencyKey == key) is { } original)
        {
            if (original.RequestHash != requestHash)
                throw PantryException.Conflict(PantryErrorCodes.IdempotencyKeyReused,
                    $"This {PantryApi.IdempotencyKeyHeader} was already used for a different request");
            return new PantryWriteResult(original.StatusCode, original.ResponseBody, true);
        }

        var now = m_timeProvider.GetUtcNow().UtcDateTime;
        var windowStart = now - s_repetitionWindow;
        if (duplicateHash is not null && !write.Force
            && await records.AnyAsync(r => r.DuplicateHash == duplicateHash && r.CreatedAt >= windowStart))
            throw PantryException.Conflict(PantryErrorCodes.PossibleDuplicate,
                "An identical request succeeded less than 2 minutes ago. Send force: true if it is not a repetition");

        var response = await action();
        var body = response is null ? null : JsonSerializer.Serialize(response, response.GetType(), m_json);

        if (key is not null || duplicateHash is not null)
        {
            m_context.IdempotencyRecords.Add(new IdempotencyRecord
            {
                Id = Guid.NewGuid(),
                HouseholdId = caller.HouseholdId,
                IdempotencyKey = key,
                RequestHash = requestHash,
                DuplicateHash = duplicateHash,
                StatusCode = write.StatusCode,
                ResponseBody = body,
                CreatedAt = now,
            });
            await m_context.SaveChangesAsync();
        }
        await transaction.CommitAsync();
        return new PantryWriteResult(write.StatusCode, body, false);
    }

    private string Hash(string endpoint, object? body) =>
        Convert.ToHexStringLower(SHA256.HashData(
            Encoding.UTF8.GetBytes($"{endpoint}\n{JsonSerializer.Serialize(body, m_json)}")));
}
