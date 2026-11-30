using HomeManager.API.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Testcontainers.PostgreSql;

namespace HomeManager.API.Tests.Infrastructure;

/// <summary>
/// Runs the real API (controllers, middleware, services, EF/Npgsql) against a throwaway
/// PostgreSQL container. Auth is replaced by <see cref="TestAuthHandler"/>.
/// Requires Docker. Never touches the Supabase project.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer m_postgres = new PostgreSqlBuilder("postgres:17-alpine")
        .Build();

    /// <summary>Instant the fake clock starts at (and returns to on <see cref="ResetAsync"/>).</summary>
    public static readonly DateTimeOffset DefaultNow = new(2026, 6, 15, 15, 0, 0, TimeSpan.Zero);

    public Seed Seed { get; private set; } = null!;

    /// <summary>Replaces the API TimeProvider (a FakeTimeProvider). <c>Clock.SetUtcNow(...)</c> works in both directions; <c>Clock.Advance(...)</c> too.</summary>
    public TestClock Clock { get; } = new(DefaultNow);

    /// <summary>Fake Frankfurter behind the "frankfurter" named HttpClient.</summary>
    public FakeRatesHandler Rates { get; } = new();

    /// <summary>
    /// Restores <see cref="Clock"/> (to <see cref="DefaultNow"/>, UTC) and <see cref="Rates"/> (no rates, no failure, no calls).
    /// Tests of the "api" collection run serially against one shared factory, so EVERY test that touches
    /// the clock or rates must call this first to not inherit state from the previous test.
    /// </summary>
    public Task ResetAsync()
    {
        Clock.SetLocalTimeZone(TimeZoneInfo.Utc);
        Clock.SetUtcNow(DefaultNow);
        Rates.Reset();
        return Task.CompletedTask;
    }

    public async Task InitializeAsync()
    {
        await m_postgres.StartAsync();

        // The API reads DATABASE_URL before any other source. Overriding it at process level
        // guarantees the tests can only reach the container, even if a real DATABASE_URL is set.
        Environment.SetEnvironmentVariable("DATABASE_URL", m_postgres.GetConnectionString());
        Environment.SetEnvironmentVariable("SUPABASE_URL", "https://auth.test.invalid");

        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var host = new Npgsql.NpgsqlConnectionStringBuilder(db.Database.GetConnectionString() ?? "").Host;
        if (host is not ("127.0.0.1" or "localhost"))
            throw new InvalidOperationException($"Refusing to run tests against non-local database host '{host}'.");

        await db.Database.EnsureCreatedAsync();

        // Minimal stand-in for Supabase's storage.objects (used by the photo-path guard).
        await db.Database.ExecuteSqlRawAsync("""
            create schema if not exists storage;
            create table if not exists storage.objects (
                bucket_id text not null,
                name      text not null,
                owner     uuid,
                primary key (bucket_id, name)
            );
            """);

        Seed = await Seed.CreateAsync(db);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
            // Primary handler of the named client; BaseAddress/Timeout from the API registration are kept.
            services.AddHttpClient("frankfurter").ConfigurePrimaryHttpMessageHandler(() => Rates);

            services
                .AddAuthentication(o =>
                {
                    o.DefaultScheme = TestAuthHandler.SchemeName;
                    o.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                    o.DefaultChallengeScheme = TestAuthHandler.SchemeName;
                    o.DefaultForbidScheme = TestAuthHandler.SchemeName;
                })
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
        });
    }

    /// <summary>HTTP client authenticated as the given user.</summary>
    public HttpClient ClientFor(TestUser user)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, user.Id.ToString());
        client.DefaultRequestHeaders.Add(TestAuthHandler.EmailHeader, user.Email);
        return client;
    }

    /// <summary>Fresh DbContext for asserting on persisted state.</summary>
    public async Task<T> QueryAsync<T>(Func<ApplicationDbContext, Task<T>> query)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await query(db);
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await m_postgres.DisposeAsync();
        await base.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
