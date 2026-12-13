using System.Security.Claims;
using System.Text.Encodings.Web;
using HomeManager.API.Data;
using HomeManager.API.Services.ApiKeys;
using HomeManager.Contracts.Pantry;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HomeManager.API.Authentication;

/// <summary>
/// Authenticates the X-Api-Key header. The principal has no user id claim on purpose: a key is not a user.
/// </summary>
public sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    private static readonly TimeSpan s_lastUsedPrecision = TimeSpan.FromMinutes(1);

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var key = Request.Headers[PantryApi.ApiKeyHeader].ToString();
        if (key.Length == 0)
            return AuthenticateResult.NoResult();

        // Own scope, like UserSyncMiddleware: the request DbContext belongs to controllers and services.
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var hash = ApiKeyService.Hash(key);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var apiKey = await db.ApiKeys.AsNoTracking().FirstOrDefaultAsync(k => k.KeyHash == hash);
        if (apiKey is null || apiKey.RevokedAt is not null || apiKey.ExpiresAt <= now)
            return AuthenticateResult.Fail("Invalid API key");

        if (apiKey.LastUsedAt is null || now - apiKey.LastUsedAt > s_lastUsedPrecision)
            await db.ApiKeys.Where(k => k.Id == apiKey.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(k => k.LastUsedAt, now));

        var claims = new List<Claim>
        {
            new(PantryAuth.ApiKeyIdClaim, apiKey.Id.ToString()),
            new(PantryAuth.ApiKeyNameClaim, apiKey.Name),
            new(PantryAuth.HouseholdIdClaim, apiKey.HouseholdId.ToString()),
        };
        claims.AddRange(apiKey.Scopes.Select(s => new Claim(PantryAuth.ScopeClaim, s)));

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
    }
}
