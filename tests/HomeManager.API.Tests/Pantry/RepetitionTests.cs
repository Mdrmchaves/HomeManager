using System.Net;
using HomeManager.API.Tests.Infrastructure;
using HomeManager.Contracts.Pantry;
using static HomeManager.API.Tests.Pantry.PantryTestSupport;

namespace HomeManager.API.Tests.Pantry;

/// <summary>Idempotency-Key, suspicious repetitions and force.</summary>
[Collection(ApiCollection.Name)]
public sealed class RepetitionTests(ApiFactory api)
{
    private static bool Replayed(HttpResponseMessage res) =>
        res.Headers.TryGetValues(PantryApi.IdempotencyReplayedHeader, out var values) && values.Single() == "true";

    [Fact]
    public async Task Same_key_and_request_replays_the_original_response()
    {
        var p = await api.NewPantryAsync();
        var product = await p.CreateProductAsync("Arroz");
        var request = new AddStockRequest(Pack(2), product.Id);

        var first = await p.SendAsync(HttpMethod.Post, "/stock/add", request, "k1");
        await p.ConsumeAsync(product.Id, 1, QuantityUnit.Package);
        api.Clock.Advance(TimeSpan.FromDays(1));
        var second = await p.SendAsync(HttpMethod.Post, "/stock/add", request, "k1");

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Created), (first.StatusCode, second.StatusCode));
        Assert.Equal((false, true), (Replayed(first), Replayed(second)));
        Assert.Equal(await first.Content.ReadAsStringAsync(), await second.Content.ReadAsStringAsync());
        Assert.Equal(first.Content.Headers.ContentType, second.Content.Headers.ContentType);
        Assert.Equal(1m, (await p.ProductAsync(product.Id)).Summary.TotalPackages);
    }

    [Fact]
    public async Task Replay_works_for_patch_and_for_responses_without_body()
    {
        var p = await api.NewPantryAsync();
        var product = await p.CreateProductAsync("Arroz");

        await p.SendAsync(HttpMethod.Patch, $"/products/{product.Id}", """{"notes":"x"}""", "k1");
        Assert.True(Replayed(await p.SendAsync(HttpMethod.Patch, $"/products/{product.Id}", """{"notes":"x"}""", "k1")));

        await p.SendAsync(HttpMethod.Delete, $"/products/{product.Id}", key: "k2");
        var again = await p.SendAsync(HttpMethod.Delete, $"/products/{product.Id}", key: "k2");
        Assert.Equal((HttpStatusCode.NoContent, true), (again.StatusCode, Replayed(again)));
    }

    [Fact]
    public async Task Same_key_with_a_different_request_is_refused()
    {
        var p = await api.NewPantryAsync();
        var product = await p.CreateProductAsync("Arroz");
        var request = new AddStockRequest(Pack(2), product.Id);
        await p.OkAsync<StockOperationResponse>(HttpMethod.Post, "/stock/add", request, "k1");

        const string reused = PantryErrorCodes.IdempotencyKeyReused;
        await p.ConflictAsync(reused, HttpMethod.Post, "/stock/add", request with { Package = Pack(3) }, "k1");
        await p.ConflictAsync(reused, HttpMethod.Post, "/stock/add", request with { Force = true }, "k1");
        await p.ConflictAsync(reused, HttpMethod.Delete, $"/products/{product.Id}", null, "k1");

        // Keys belong to the household.
        var other = await api.NewPantryAsync();
        await other.OkAsync<ProductSummary>(HttpMethod.Post, "/products", new CreateProductRequest("Arroz", ContentUnit.G), "k1");
    }

    [Fact]
    public async Task Failed_request_does_not_spend_the_key()
    {
        var p = await api.NewPantryAsync();
        var product = await p.CreateProductAsync("Arroz");
        var request = new RemoveStockRequest(1, QuantityUnit.Package, product.Id);
        await p.ConflictAsync(PantryErrorCodes.InsufficientStock, HttpMethod.Post, "/stock/consume", request, "k1");
        await p.AddAsync(product.Id, Pack(1));

        var retry = await p.SendAsync(HttpMethod.Post, "/stock/consume", request, "k1");

        Assert.Equal((HttpStatusCode.OK, false), (retry.StatusCode, Replayed(retry)));
    }

    [Fact]
    public async Task Concurrent_requests_with_the_same_key_run_once()
    {
        var p = await api.NewPantryAsync();
        var product = await p.CreateProductAsync("Arroz");

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            p.SendAsync(HttpMethod.Post, "/stock/add", new AddStockRequest(Pack(1), product.Id), "k1")));

        Assert.All(results, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        Assert.Equal(7, results.Count(Replayed));
        Assert.Single((await Task.WhenAll(results.Select(r => r.Content.ReadAsStringAsync()))).Distinct());
        Assert.Equal(1m, (await p.ProductAsync(product.Id)).Summary.TotalPackages);
    }

    [Fact]
    public async Task Key_is_mandatory_with_an_api_key_and_limited_in_size()
    {
        var p = await api.NewPantryAsync();
        var agent = new PantryClient(api, api.KeyClient((await api.CreateKeyAsync(p.Household)).Key), p.Household, false);
        var request = new CreateProductRequest("Arroz", ContentUnit.G);

        Assert.Contains(PantryApi.IdempotencyKeyHeader, (await agent.InvalidAsync(HttpMethod.Post, "/products", request)).Message);
        await agent.FailAsync(HttpStatusCode.BadRequest, PantryErrorCodes.Validation, HttpMethod.Post, "/products", request, new string('k', 201));
        // Search is a read, so it needs no key.
        await agent.OkAsync<List<ProductSearchResult>>(HttpMethod.Post, "/products/search", new SearchProductsRequest(["x"]));
        await agent.OkAsync<ProductSummary>(HttpMethod.Post, "/products", request, "k1");
    }

    [Fact]
    public async Task Identical_request_within_two_minutes_needs_force()
    {
        var p = await api.NewPantryAsync();
        var product = await p.CreateProductAsync("Arroz");
        var line = new PurchaseLineRequest(Pack(9), product.Id);
        var remove = new RemoveStockRequest(1, QuantityUnit.Package, product.Id);

        foreach (var (path, body, forced) in new (string, object, object)[]
                 {
                     ("/purchases", new RegisterPurchaseRequest(Today, [line]), new RegisterPurchaseRequest(Today, [line], Force: true)),
                     ("/stock/add", new AddStockRequest(Pack(1), product.Id), new AddStockRequest(Pack(1), product.Id, Force: true)),
                     ("/stock/consume", remove, remove with { Force = true }),
                     ("/stock/discard", remove, remove with { Force = true }),
                 })
        {
            // The first one is forced: force does not take part in the comparison.
            Assert.True((await p.SendAsync(HttpMethod.Post, path, forced, $"{path}-1")).IsSuccessStatusCode);
            await p.ConflictAsync(PantryErrorCodes.PossibleDuplicate, HttpMethod.Post, path, body, $"{path}-2");
            await p.ConflictAsync(PantryErrorCodes.PossibleDuplicate, HttpMethod.Post, path, body);
            Assert.True((await p.SendAsync(HttpMethod.Post, path, forced, $"{path}-2")).IsSuccessStatusCode);
        }

        await p.OkAsync<StockOperationResponse>(HttpMethod.Post, "/stock/consume", remove with { Quantity = 2 });
        api.Clock.Advance(TimeSpan.FromSeconds(121));
        await p.OkAsync<StockOperationResponse>(HttpMethod.Post, "/stock/consume", remove);
    }
}
