using HomeManager.API.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace HomeManager.API.Tests.Infrastructure;

/// <summary>
/// Runs the real API (controllers, middleware, services, EF/Npgsql) against a throwaway
/// PostgreSQL container. Auth is replaced by <see cref="TestAuthHandler"/>.
/// Requires Docker. Never touches the Supabase project.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer m_postgres = new PostgreSqlBuilder()
        .WithImage("postgres:17-alpine")
        .Build();

    public Seed Seed { get; private set; } = null!;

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
            services
                .AddAuthentication(o =>
                {
                    o.DefaultScheme = TestAuthHandler.Scheme;
                    o.DefaultAuthenticateScheme = TestAuthHandler.Scheme;
                    o.DefaultChallengeScheme = TestAuthHandler.Scheme;
                    o.DefaultForbidScheme = TestAuthHandler.Scheme;
                })
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.Scheme, _ => { });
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
