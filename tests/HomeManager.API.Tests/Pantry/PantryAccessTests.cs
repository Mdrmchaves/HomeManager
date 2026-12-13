using System.Net;
using HomeManager.API.Tests.Infrastructure;
using HomeManager.Contracts.Pantry;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static HomeManager.API.Tests.Pantry.PantryTestSupport;

namespace HomeManager.API.Tests.Pantry;

/// <summary>Cross-household access and key scopes for every pantry endpoint, with a JWT and with a key.</summary>
[Collection(ApiCollection.Name)]
public sealed class PantryAccessTests(ApiFactory api)
{
    private sealed record Victim(Guid Product, Guid Lot, Guid Operation, Guid Purchase, Guid Item, Guid Category, Guid Location);

    /// <param name="Template">Route as declared, to prove that no endpoint was forgotten.</param>
    private sealed record Call(HttpMethod Method, string Template, string Path, object? Body, bool IsRead = false);

    private static async Task<Victim> SeedVictimAsync(PantryClient p)
    {
        var product = await p.CreateProductAsync("Segredo");
        var purchase = await p.PurchaseAsync(new PurchaseLineRequest(Pack(2, 100), product.Id));
        var item = await p.OkAsync<ShoppingItemResponse>(HttpMethod.Post, "/shopping-list", new AddShoppingItemRequest(product.Id));
        return new Victim(product.Id, purchase.Lines[0].LotId!.Value, purchase.Summary.OperationId, purchase.Summary.Id, item.Id,
            p.Household.CategoryId, p.Household.LocationId);
    }

    /// <summary>One call per endpoint, plus one per extra id it accepts, all pointing at the victim's data.</summary>
    private static List<Call> CallsAgainst(Victim v, Guid ownProduct) =>
    [
        new(HttpMethod.Get, "products", $"/products?categoryId={v.Category}", null, true),
        new(HttpMethod.Get, "products", $"/products?locationId={v.Location}", null, true),
        new(HttpMethod.Get, "products/{id:guid}", $"/products/{v.Product}", null, true),
        new(HttpMethod.Post, "products", "/products", new CreateProductRequest("X", ContentUnit.G, CategoryId: v.Category)),
        new(HttpMethod.Post, "products", "/products", new CreateProductRequest("X", ContentUnit.G, DefaultLocationId: v.Location)),
        new(HttpMethod.Patch, "products/{id:guid}", $"/products/{v.Product}", """{"name":"X"}"""),
        new(HttpMethod.Patch, "products/{id:guid}", $"/products/{ownProduct}", $$"""{"categoryId":"{{v.Category}}"}"""),
        new(HttpMethod.Patch, "products/{id:guid}", $"/products/{ownProduct}", $$"""{"defaultLocationId":"{{v.Location}}"}"""),
        new(HttpMethod.Delete, "products/{id:guid}", $"/products/{v.Product}", null),
        new(HttpMethod.Post, "products/{id:guid}/restore", $"/products/{v.Product}/restore", null),
        new(HttpMethod.Post, "stock/add", "/stock/add", new AddStockRequest(Pack(1), v.Product)),
        new(HttpMethod.Post, "stock/add", "/stock/add", new AddStockRequest(new PackageDetails(1, LocationId: v.Location), ownProduct)),
        new(HttpMethod.Post, "stock/consume", "/stock/consume", new RemoveStockRequest(1, QuantityUnit.Package, v.Product)),
        new(HttpMethod.Post, "stock/consume", "/stock/consume", new RemoveStockRequest(1, QuantityUnit.Package, LotId: v.Lot)),
        new(HttpMethod.Post, "stock/discard", "/stock/discard", new RemoveStockRequest(1, QuantityUnit.Package, LotId: v.Lot)),
        new(HttpMethod.Patch, "lots/{id:guid}", $"/lots/{v.Lot}", """{"quantity":0}"""),
        new(HttpMethod.Post, "operations/{operationId:guid}/revert", $"/operations/{v.Operation}/revert", null),
        new(HttpMethod.Post, "purchases", "/purchases", new RegisterPurchaseRequest(Today, [new(Pack(1), v.Product)])),
        new(HttpMethod.Post, "purchases", "/purchases",
            new RegisterPurchaseRequest(Today, [new(Pack(1), Description: "X")], CloseShoppingItemIds: [v.Item])),
        new(HttpMethod.Get, "purchases", $"/purchases?productId={v.Product}", null, true),
        new(HttpMethod.Get, "purchases/{id:guid}", $"/purchases/{v.Purchase}", null, true),
        new(HttpMethod.Post, "shopping-list", "/shopping-list", new AddShoppingItemRequest(v.Product)),
        new(HttpMethod.Patch, "shopping-list/{id:guid}", $"/shopping-list/{v.Item}", """{"note":"X"}"""),
        new(HttpMethod.Delete, "shopping-list/{id:guid}", $"/shopping-list/{v.Item}", null),
    ];

    /// <summary>Endpoints that take no id: they are covered by the household check and by what they return.</summary>
    private static readonly Call[] s_withoutIds =
    [
        new(HttpMethod.Get, "products", "/products", null, true),
        new(HttpMethod.Post, "products/search", "/products/search", new SearchProductsRequest(["segredo"]), true),
        new(HttpMethod.Get, "alerts", "/alerts?expiringWithinDays=365", null, true),
        new(HttpMethod.Get, "purchases", "/purchases", null, true),
        new(HttpMethod.Get, "shopping-list", "/shopping-list", null, true),
        new(HttpMethod.Get, "lookups", "/lookups", null, true),
    ];

    private async Task<PantryClient> AgentAsync(PantryClient owner, params string[] scopes) =>
        new(api, api.KeyClient((await api.CreateKeyAsync(owner.Household, scopes: scopes)).Key), owner.Household, withHousehold: false);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Foreign_ids_are_404_on_every_endpoint_and_nothing_changes(bool withKey)
    {
        var victim = await api.NewPantryAsync();
        var v = await SeedVictimAsync(victim);
        var before = await SnapshotAsync(victim, v);
        var attacker = await api.NewPantryAsync();
        var own = await attacker.CreateProductAsync("Meu");
        var client = withKey ? await AgentAsync(attacker) : attacker;

        foreach (var call in CallsAgainst(v, own.Id))
            await client.FailAsync(HttpStatusCode.NotFound, PantryErrorCodes.NotFound, call.Method, call.Path, call.Body, Guid.NewGuid().ToString());
        foreach (var call in s_withoutIds)
        {
            var body = await (await client.SendAsync(call.Method, call.Path, call.Body)).Content.ReadAsStringAsync();
            Assert.Contains("\"success\":true", body);
            Assert.DoesNotContain(v.Product.ToString(), body);
            Assert.DoesNotContain(v.Purchase.ToString(), body);
            Assert.DoesNotContain(v.Location.ToString(), body);
        }

        Assert.Equal(before, await SnapshotAsync(victim, v));
    }

    [Fact]
    public async Task Foreign_household_id_is_404_on_every_endpoint()
    {
        var victim = await api.NewPantryAsync();
        var v = await SeedVictimAsync(victim);
        var attacker = await api.NewPantryAsync();
        var jwt = new PantryClient(api, attacker.Http, victim.Household);
        var key = new PantryClient(api, (await AgentAsync(attacker)).Http, victim.Household);

        foreach (var client in new[] { jwt, key })
            foreach (var call in CallsAgainst(v, v.Product).Concat(s_withoutIds))
                await client.FailAsync(HttpStatusCode.NotFound, PantryErrorCodes.NotFound, call.Method, call.Path, call.Body, "k");
    }

    [Fact]
    public async Task Each_scope_opens_only_its_endpoints()
    {
        var p = await api.NewPantryAsync();
        var v = await SeedVictimAsync(p);
        var reader = await AgentAsync(p, PantryApi.ReadScope);
        var writer = await AgentAsync(p, PantryApi.WriteScope);
        // Unknown ids: an allowed call ends in 404 or 200, never in 403.
        var none = new Victim(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        foreach (var call in CallsAgainst(none, v.Product).Concat(s_withoutIds))
        {
            var denied = call.IsRead ? writer : reader;
            var allowed = call.IsRead ? reader : writer;
            var res = await denied.SendAsync(call.Method, call.Path, call.Body, Guid.NewGuid().ToString());
            Assert.Equal((call.Path, HttpStatusCode.Forbidden), (call.Path, res.StatusCode));
            Assert.Empty(await res.Content.ReadAsStringAsync());
            var ok = (await allowed.SendAsync(call.Method, call.Path, call.Body, Guid.NewGuid().ToString())).StatusCode;
            Assert.True(ok is HttpStatusCode.OK or HttpStatusCode.NotFound, $"{call.Method} {call.Path}: {ok}");
        }
    }

    [Fact]
    public async Task Every_pantry_endpoint_is_covered_by_these_tests()
    {
        await api.ResetAsync();
        var declared = api.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>()
            .Where(a => a.AttributeRouteInfo!.Template!.StartsWith("api/pantry"))
            .Select(a => $"{a.ActionConstraints!.OfType<Microsoft.AspNetCore.Mvc.ActionConstraints.HttpMethodActionConstraint>().Single().HttpMethods.Single()} {a.AttributeRouteInfo!.Template!["api/pantry/".Length..]}")
            .Order().ToList();
        var none = new Victim(default, default, default, default, default, default, default);
        var covered = CallsAgainst(none, default).Concat(s_withoutIds).Select(c => $"{c.Method} {c.Template}").Distinct().Order().ToList();

        Assert.Equal(21, declared.Count);
        Assert.Equal(declared, covered);
    }

    [Fact]
    public async Task Changes_made_with_a_key_are_signed_by_the_key()
    {
        var p = await api.NewPantryAsync();
        var agent = await AgentAsync(p);
        var product = await agent.OkAsync<ProductSummary>(HttpMethod.Post, "/products", new CreateProductRequest("Arroz", ContentUnit.G), "k1");
        var purchase = await agent.OkAsync<PurchaseDetail>(HttpMethod.Post, "/purchases",
            new RegisterPurchaseRequest(Today, [new(Pack(1), product.Id)]), "k2");
        var item = await agent.OkAsync<ShoppingItemResponse>(HttpMethod.Post, "/shopping-list", new AddShoppingItemRequest(product.Id), "k3");

        Assert.Equal((ChangeSource.Agent, ChangeSource.Agent), (purchase.Summary.Source, item.Source));
        var movement = (await p.ProductAsync(product.Id)).RecentMovements.Single();
        Assert.Equal((ChangeSource.Agent, "Mordomo"), (movement.Source, movement.ActorName));
    }

    private static async Task<string> SnapshotAsync(PantryClient p, Victim v)
    {
        var product = await p.ProductAsync(v.Product);
        var item = (await p.GetAsync<ShoppingList>("/shopping-list")).Items.Single();
        var count = await p.Api.QueryAsync(db => db.StockMovements.CountAsync(m => m.HouseholdId == p.Household.Id));
        return $"{product.Summary} {product.Lots.Single()} {item} {count}";
    }
}
