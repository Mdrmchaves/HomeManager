using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeManager.API.Tests.Infrastructure;
using HomeManager.Contracts.Pantry;
using Microsoft.EntityFrameworkCore;

namespace HomeManager.API.Tests.Pantry;

public sealed record CreatedKey(Guid Id, string Key, string Prefix);

/// <summary>HTTP helpers shared by the pantry tests.</summary>
internal static class PantryTestSupport
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Day in UTC-3 at <see cref="ApiFactory.DefaultNow"/>.</summary>
    public static readonly DateOnly Today = new(2026, 6, 15);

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

    /// <summary>Resets the factory, creates an isolated household and returns its owner's pantry client.</summary>
    public static async Task<PantryClient> NewPantryAsync(this ApiFactory api)
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        return new PantryClient(api, api.ClientFor(h.User), h);
    }

    public static PackageDetails Pack(
        decimal quantity, decimal? content = null, QuantityUnit? unit = null, DateOnly? expiresOn = null) =>
        new(quantity, PackageContent: content, PackageContentUnit: unit, ExpiresOn: expiresOn);
}

/// <summary>Typed pantry calls. With a JWT client every URL carries the household id.</summary>
internal sealed class PantryClient(ApiFactory api, HttpClient http, IsolatedHousehold household, bool withHousehold = true)
{
    public ApiFactory Api => api;
    public HttpClient Http => http;
    public IsolatedHousehold Household => household;

    public string Url(string path) => PantryApi.BasePath + path
        + (withHousehold ? (path.Contains('?') ? "&" : "?") + $"householdId={household.Id}" : "");

    public Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null, string? key = null)
    {
        var request = new HttpRequestMessage(method, Url(path));
        if (body is string raw)
            request.Content = new StringContent(raw, System.Text.Encoding.UTF8, "application/json");
        else if (body is not null)
            request.Content = JsonContent.Create(body, body.GetType(), options: PantryTestSupport.Json);
        if (key is not null)
            request.Headers.Add(PantryApi.IdempotencyKeyHeader, key);
        return http.SendAsync(request);
    }

    public async Task<T> OkAsync<T>(HttpMethod method, string path, object? body = null, string? key = null)
    {
        var res = await SendAsync(method, path, body, key);
        Assert.True(res.IsSuccessStatusCode, $"{method} {path}: {(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<PantryResponse<T>>(PantryTestSupport.Json))!.Data;
    }

    public async Task<PantryError> FailAsync(
        HttpStatusCode status, string code, HttpMethod method, string path, object? body = null, string? key = null)
    {
        var res = await SendAsync(method, path, body, key);
        var text = await res.Content.ReadAsStringAsync();
        Assert.True(res.StatusCode == status, $"{method} {path}: expected {status}, got {(int)res.StatusCode} {text}");
        var error = JsonSerializer.Deserialize<PantryError>(text, PantryTestSupport.Json)!;
        Assert.Equal(code, error.Code);
        Assert.False(error.Success);
        return error;
    }

    public Task<PantryError> ConflictAsync(string code, HttpMethod method, string path, object? body = null, string? key = null) =>
        FailAsync(HttpStatusCode.Conflict, code, method, path, body, key);

    public Task<PantryError> InvalidAsync(HttpMethod method, string path, object? body = null, string code = PantryErrorCodes.Validation) =>
        FailAsync(HttpStatusCode.BadRequest, code, method, path, body);

    public Task<T> GetAsync<T>(string path) => OkAsync<T>(HttpMethod.Get, path);

    public Task<ProductSummary> CreateProductAsync(
        string name, ContentUnit unit = ContentUnit.G, decimal? min = null, QuantityUnit? minUnit = null) =>
        OkAsync<ProductSummary>(HttpMethod.Post, "/products", new CreateProductRequest(name, unit, min, minUnit));

    public Task<StockOperationResponse> AddAsync(Guid productId, PackageDetails package) =>
        OkAsync<StockOperationResponse>(HttpMethod.Post, "/stock/add", new AddStockRequest(package, productId, Force: true));

    public Task<StockOperationResponse> ConsumeAsync(Guid productId, decimal quantity, QuantityUnit unit) =>
        OkAsync<StockOperationResponse>(HttpMethod.Post, "/stock/consume",
            new RemoveStockRequest(quantity, unit, productId, Force: true));

    public Task<PurchaseDetail> PurchaseAsync(params PurchaseLineRequest[] lines) =>
        OkAsync<PurchaseDetail>(HttpMethod.Post, "/purchases",
            new RegisterPurchaseRequest(PantryTestSupport.Today, lines, Force: true));

    public Task<RevertResponse> RevertAsync(Guid operationId) =>
        OkAsync<RevertResponse>(HttpMethod.Post, $"/operations/{operationId}/revert");

    public Task<ProductDetail> ProductAsync(Guid id) => GetAsync<ProductDetail>($"/products/{id}");

    public Task DeleteProductAsync(Guid id) => NoContentAsync($"/products/{id}");

    public async Task NoContentAsync(string path) =>
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, path)).StatusCode);

    /// <summary>Every lot of the household holds exactly the sum of its movements.</summary>
    public async Task AssertLedgerMatchesAsync()
    {
        var lots = await api.QueryAsync(db => db.StockLots
            .Where(l => l.HouseholdId == household.Id)
            .Select(l => new { l.Id, l.Quantity, Sum = db.StockMovements.Where(m => m.LotId == l.Id).Sum(m => m.PackagesDelta) })
            .ToListAsync());
        Assert.NotEmpty(lots);
        Assert.All(lots, l => Assert.Equal(l.Sum, l.Quantity));
    }
}
