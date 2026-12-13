using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeManager.API.Tests.Infrastructure;
using HomeManager.Contracts.Pantry;
using Microsoft.EntityFrameworkCore;
using static HomeManager.API.Tests.Pantry.PantryTestSupport;

namespace HomeManager.API.Tests.Pantry;

[Collection(ApiCollection.Name)]
public sealed class ApiKeyTests(ApiFactory api)
{
    private const string Lookups = "/api/pantry/lookups";

    [Fact]
    public async Task Key_is_shown_once_and_only_its_hash_is_stored()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);

        var created = await api.CreateKeyAsync(h);

        Assert.Matches("^hm_[A-Za-z0-9_-]{43}$", created.Key);
        Assert.StartsWith(created.Prefix, created.Key);
        var stored = await api.QueryAsync(db => db.ApiKeys.SingleAsync(k => k.Id == created.Id));
        Assert.Matches("^[0-9a-f]{64}$", stored.KeyHash);
        Assert.Equal(h.User.Id, stored.CreatedBy);

        var list = await api.ClientFor(h.User).GetStringAsync(KeysUrl(h.Id));
        Assert.Contains(created.Prefix, list);
        Assert.DoesNotContain(created.Key, list);
        Assert.DoesNotContain(stored.KeyHash, list);
    }

    [Fact]
    public async Task Key_reads_its_own_household_and_records_last_use()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var other = await Seed.CreateHouseholdAsync(api);
        var key = await api.CreateKeyAsync(h);
        var client = api.KeyClient(key.Key);

        var body = await client.GetFromJsonAsync<JsonElement>(Lookups);
        Assert.Equal(h.LocationId, body.GetProperty("data").GetProperty("locations")[0].GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"{Lookups}?householdId={h.Id}")).StatusCode);

        var foreign = await client.GetAsync($"{Lookups}?householdId={other.Id}");
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(PantryErrorCodes.NotFound, (await foreign.Content.ReadFromJsonAsync<PantryError>(Json))!.Code);

        var lastUsed = await api.QueryAsync(db => db.ApiKeys.Where(k => k.Id == key.Id).Select(k => k.LastUsedAt).SingleAsync());
        Assert.Equal(ApiFactory.DefaultNow.UtcDateTime, lastUsed);
    }

    [Fact]
    public async Task Jwt_needs_a_household_it_belongs_to()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var other = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"{Lookups}?householdId={h.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(Lookups)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Lookups}?householdId={other.Id}")).StatusCode);
    }

    [Fact]
    public async Task Key_is_rejected_by_every_endpoint_outside_the_pantry()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.KeyClient((await api.CreateKeyAsync(h)).Key);

        string[] urls =
        [
            $"/api/finance/accounts?householdId={h.Id}",
            $"/api/planning?householdId={h.Id}",
            $"/api/tasks?householdId={h.Id}&date=2026-06-15",
            $"/api/inventory/items?householdId={h.Id}",
            $"/api/households/{h.Id}/locations",
            $"/api/households/{h.Id}/categories",
            "/api/household",
            "/api/users/me",
            $"/api/household/{h.Id}",
            KeysUrl(h.Id),
        ];
        foreach (var url in urls)
        {
            // Works for a person, so the 401 is about the credential and not about a wrong URL.
            Assert.Equal((url, HttpStatusCode.OK), (url, (await api.ClientFor(h.User).GetAsync(url)).StatusCode));
            Assert.Equal((url, HttpStatusCode.Unauthorized), (url, (await client.GetAsync(url)).StatusCode));
        }

        var create = await client.PostAsJsonAsync(KeysUrl(h.Id), new { name = "x", scopes = new[] { "pantry:read" } });
        Assert.Equal(HttpStatusCode.Unauthorized, create.StatusCode);
    }

    [Fact]
    public async Task Missing_unknown_expired_and_revoked_keys_get_401_without_body()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);

        await AssertUnauthorized(api.CreateClient());
        await AssertUnauthorized(api.KeyClient("hm_unknown"));

        var expiring = await api.CreateKeyAsync(h, expiresAt: ApiFactory.DefaultNow.AddHours(1));
        Assert.Equal(HttpStatusCode.OK, (await api.KeyClient(expiring.Key).GetAsync(Lookups)).StatusCode);
        api.Clock.SetUtcNow(ApiFactory.DefaultNow.AddHours(1));
        await AssertUnauthorized(api.KeyClient(expiring.Key));

        var revoked = await api.CreateKeyAsync(h);
        Assert.Equal(HttpStatusCode.OK, (await api.KeyClient(revoked.Key).GetAsync(Lookups)).StatusCode);
        var owner = api.ClientFor(h.User);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"{KeysUrl(h.Id)}/{revoked.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"{KeysUrl(h.Id)}/{revoked.Id}")).StatusCode);
        await AssertUnauthorized(api.KeyClient(revoked.Key));

        static async Task AssertUnauthorized(HttpClient client)
        {
            var res = await client.GetAsync(Lookups);
            Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
            Assert.Empty(await res.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task Invalid_key_is_not_rescued_by_a_valid_jwt()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        client.DefaultRequestHeaders.Add(PantryApi.ApiKeyHeader, "hm_unknown");

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"{Lookups}?householdId={h.Id}")).StatusCode);
    }

    [Fact]
    public async Task Key_without_the_read_scope_gets_403_without_body()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var key = await api.CreateKeyAsync(h, scopes: PantryApi.WriteScope);

        var res = await api.KeyClient(key.Key).GetAsync(Lookups);

        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        Assert.Empty(await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Only_the_owner_manages_keys()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var key = await api.CreateKeyAsync(h);
        var member = await Seed.CreateUserAsync(api);
        await Seed.AddMemberAsync(api, h.Id, member);
        var outsider = await Seed.CreateHouseholdAsync(api);

        await AssertAll(api.ClientFor(member), HttpStatusCode.Forbidden);
        await AssertAll(api.ClientFor(outsider.User), HttpStatusCode.NotFound);

        // The owner of another household cannot reach the key through their own route either.
        var res = await api.ClientFor(outsider.User).DeleteAsync($"{KeysUrl(outsider.Id)}/{key.Id}");
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Null(await api.QueryAsync(db => db.ApiKeys.Where(k => k.Id == key.Id).Select(k => k.RevokedAt).SingleAsync()));

        async Task AssertAll(HttpClient client, HttpStatusCode expected)
        {
            var body = new { name = "x", scopes = new[] { PantryApi.ReadScope } };
            Assert.Equal(expected, (await client.GetAsync(KeysUrl(h.Id))).StatusCode);
            Assert.Equal(expected, (await client.PostAsJsonAsync(KeysUrl(h.Id), body)).StatusCode);
            Assert.Equal(expected, (await client.DeleteAsync($"{KeysUrl(h.Id)}/{key.Id}")).StatusCode);
        }
    }

    [Theory]
    [InlineData("""{"name":"","scopes":["pantry:read"]}""")]
    [InlineData("""{"name":"x","scopes":[]}""")]
    [InlineData("""{"name":"x"}""")]
    [InlineData("""{"name":"x","scopes":["finance:read"]}""")]
    [InlineData("""{"name":"x","scopes":["pantry:read"],"expiresAt":"2020-01-01T00:00:00Z"}""")]
    public async Task Invalid_key_request_returns_400(string json)
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);

        var res = await api.ClientFor(h.User).PostAsync(KeysUrl(h.Id),
            new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Each_key_is_limited_to_60_requests_per_minute()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var busy = api.KeyClient((await api.CreateKeyAsync(h)).Key);
        var other = api.KeyClient((await api.CreateKeyAsync(h)).Key);

        for (var i = 0; i < 60; i++)
            Assert.Equal(HttpStatusCode.OK, (await busy.GetAsync(Lookups)).StatusCode);

        var limited = await busy.GetAsync(Lookups);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.InRange(limited.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 1, 60);
        Assert.Empty(await limited.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await other.GetAsync(Lookups)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await api.ClientFor(h.User).GetAsync($"{Lookups}?householdId={h.Id}")).StatusCode);
    }

    [Fact]
    public async Task Using_a_key_never_creates_a_user()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var key = await api.CreateKeyAsync(h);
        var before = await api.QueryAsync(db => db.Users.CountAsync());

        await api.KeyClient(key.Key).GetAsync(Lookups);

        Assert.Equal(before, await api.QueryAsync(db => db.Users.CountAsync()));
    }
}
