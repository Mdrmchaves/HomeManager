using System.Globalization;
using System.Threading.RateLimiting;
using HomeManager.Contracts.Pantry;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace HomeManager.API.Authentication;

/// <summary>
/// The pantry accepts a person (default scheme) or an agent (API key). Nothing else in the API names
/// these schemes, so a key is worthless outside the pantry controllers.
/// </summary>
public static class PantryAuth
{
    public const string ApiKeyScheme = "ApiKey";

    /// <summary>Picks the API key scheme when the header is present, the default scheme otherwise.</summary>
    public const string Scheme = "Pantry";

    public const string ReadPolicy = PantryApi.ReadScope;
    public const string WritePolicy = PantryApi.WriteScope;

    public const string ApiKeyIdClaim = "api_key_id";
    public const string ApiKeyNameClaim = "api_key_name";
    public const string HouseholdIdClaim = "household_id";
    public const string ScopeClaim = "scope";

    private const int RequestsPerMinute = 60;

    public static IServiceCollection AddPantryAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(ApiKeyScheme, _ => { })
            .AddPolicyScheme(Scheme, null, options => options.ForwardDefaultSelector = context =>
            {
                if (context.Request.Headers.ContainsKey(PantryApi.ApiKeyHeader))
                    return ApiKeyScheme;
                var defaults = context.RequestServices.GetRequiredService<IOptions<AuthenticationOptions>>().Value;
                return defaults.DefaultAuthenticateScheme ?? defaults.DefaultScheme;
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(ReadPolicy, policy => RequireScope(policy, PantryApi.ReadScope))
            .AddPolicy(WritePolicy, policy => RequireScope(policy, PantryApi.WriteScope));

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                context.User.FindFirst(ApiKeyIdClaim)?.Value is { } keyId
                    ? RateLimitPartition.GetFixedWindowLimiter(keyId, _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = RequestsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                    })
                    : RateLimitPartition.GetNoLimiter(string.Empty));
            options.OnRejected = (context, _) =>
            {
                var retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait)
                    ? wait
                    : TimeSpan.FromMinutes(1);
                context.HttpContext.Response.Headers.RetryAfter =
                    Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                return ValueTask.CompletedTask;
            };
        });

        return services;
    }

    private static void RequireScope(AuthorizationPolicyBuilder policy, string scope) =>
        policy
            .AddAuthenticationSchemes(Scheme)
            .RequireAuthenticatedUser()
            .RequireAssertion(context =>
                !context.User.HasClaim(c => c.Type == ApiKeyIdClaim) || context.User.HasClaim(ScopeClaim, scope));
}
