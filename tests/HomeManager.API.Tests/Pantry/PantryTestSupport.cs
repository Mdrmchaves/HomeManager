using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeManager.API.Tests.Infrastructure;
using HomeManager.Contracts.Pantry;

namespace HomeManager.API.Tests.Pantry;

public sealed record CreatedKey(Guid Id, string Key, string Prefix);

/// <summary>HTTP helpers shared by the pantry tests.</summary>
internal static class PantryTestSupport
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string KeysUrl(Guid householdId) => $"/api/households/{householdId}/api-keys";

    public static async Task<CreatedKey> CreateKeyAsync(
        this ApiFactory api, IsolatedHousehold h, string name = "Mordomo", DateTimeOffset? expiresAt = null, params string[] scopes)
    {
        var res = await api.ClientFor(h.User).PostAsJsonAsync(KeysUrl(h.Id), new
        {
            name,
            scopes = scopes.Length > 0 ? scopes : [PantryApi.ReadScope, PantryApi.WriteScope],
            expiresAt,
        });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("data").Deserialize<CreatedKey>(Json)!;
    }

    /// <summary>Client that only sends X-Api-Key, like the MCP does.</summary>
    public static HttpClient KeyClient(this ApiFactory api, string key)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Add(PantryApi.ApiKeyHeader, key);
        return client;
    }
}
