using System.Security.Claims;
using HomeManager.API.Authentication;
using HomeManager.API.Data;
using HomeManager.Contracts.Pantry;
using Microsoft.EntityFrameworkCore;

namespace HomeManager.API.Services.Pantry;

/// <summary>Who is calling and for which household. Exactly one of UserId and ApiKeyId is set.</summary>
public sealed record PantryCaller(Guid HouseholdId, Guid? UserId, Guid? ApiKeyId)
{
    public ChangeSource Source => ApiKeyId is null ? ChangeSource.Manual : ChangeSource.Agent;
}

public class PantryCallerResolver
{
    private readonly ApplicationDbContext m_context;

    public PantryCallerResolver(ApplicationDbContext context)
    {
        m_context = context;
    }

    /// <param name="householdId">From the query string: required for a person, optional for a key.</param>
    public async Task<PantryCaller> ResolveAsync(ClaimsPrincipal principal, Guid? householdId)
    {
        if (principal.FindFirst(PantryAuth.ApiKeyIdClaim) is { } keyId)
        {
            var keyHousehold = Guid.Parse(principal.FindFirst(PantryAuth.HouseholdIdClaim)!.Value);
            if (householdId is not null && householdId != keyHousehold)
                throw PantryException.NotFound("Household");
            return new PantryCaller(keyHousehold, null, Guid.Parse(keyId.Value));
        }

        if (householdId is null)
            throw PantryException.Validation("householdId is required");

        var userId = Guid.Parse(
            principal.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? principal.FindFirst("sub")?.Value
            ?? throw new UnauthorizedAccessException("User ID not found in token"));
        if (!await m_context.HouseholdUsers.AnyAsync(hu => hu.HouseholdId == householdId && hu.UserId == userId))
            throw PantryException.NotFound("Household");
        return new PantryCaller(householdId.Value, userId, null);
    }
}
