using System.Net;
using HomeManager.API.Models.Inventory;
using HomeManager.API.Tests.Infrastructure;
using HomeManager.Contracts.Pantry;
using Microsoft.EntityFrameworkCore;
using static HomeManager.API.Tests.Pantry.PantryTestSupport;

namespace HomeManager.API.Tests.Pantry;

[Collection(ApiCollection.Name)]
public sealed class ProductTests(ApiFactory api)
{
    [Fact]
    public async Task Name_is_unique_ignoring_case_and_outer_spaces_even_when_deleted()
    {
        var p = await api.NewPantryAsync();
        var product = await p.CreateProductAsync("Pão de Açúcar");

        var error = await p.ConflictAsync(PantryErrorCodes.ProductExists, HttpMethod.Post, "/products",
            new CreateProductRequest("  PÃO DE AÇÚCAR ", ContentUnit.G));
        Assert.Equal(product.Id, error.ExistingId);
        Assert.DoesNotContain("deleted", error.Message);

        await p.DeleteProductAsync(product.Id);
        error = await p.ConflictAsync(PantryErrorCodes.ProductExists, HttpMethod.Post, "/products",
            new CreateProductRequest("pão de açúcar", ContentUnit.G));
        Assert.Equal(product.Id, error.ExistingId);
        Assert.Contains("deleted and has to be restored", error.Message);

        // Another household is free to use the name.
        var other = await api.NewPantryAsync();
        await other.CreateProductAsync("Pão de Açúcar");
    }

    [Fact]
    public async Task Patch_changes_sent_fields_clears_nulls_and_keeps_the_rest()
    {
        var p = await api.NewPantryAsync();
        var product = await p.OkAsync<ProductSummary>(HttpMethod.Post, "/products", new CreateProductRequest(
            "Trigo", ContentUnit.G, 2, QuantityUnit.Package, p.Household.CategoryId, p.Household.LocationId, "integral"));
        Assert.StartsWith("Categoria ", product.CategoryName);

        var renamed = await p.OkAsync<ProductSummary>(HttpMethod.Patch, $"/products/{product.Id}", """{"name":"Farinha"}""");
        Assert.Equal(("Farinha", 2m, p.Household.CategoryId), (renamed.Name, renamed.MinQuantity, renamed.CategoryId));

        await p.OkAsync<ProductSummary>(HttpMethod.Patch, $"/products/{product.Id}",
            """{"minQuantity":null,"minUnit":null,"categoryId":null,"defaultLocationId":null,"notes":null}""");
        var detail = await p.ProductAsync(product.Id);
        Assert.Equal(("Farinha", null, null, null, null, null),
            (detail.Summary.Name, detail.Summary.MinQuantity, detail.Summary.MinUnit, detail.Summary.CategoryId, detail.DefaultLocationId, detail.Notes));

        var min = await p.OkAsync<ProductSummary>(HttpMethod.Patch, $"/products/{product.Id}", """{"minQuantity":1,"minUnit":"kg"}""");
        Assert.Equal((1000m, QuantityUnit.G), (min.MinQuantity, min.MinUnit));

        await p.InvalidAsync(HttpMethod.Patch, $"/products/{product.Id}", """{"name":null}""");
        await p.InvalidAsync(HttpMethod.Patch, $"/products/{product.Id}", """{"minQuantity":null}""");
        await p.InvalidAsync(HttpMethod.Patch, $"/products/{product.Id}", """{"minQuantity":1}""");
        await p.CreateProductAsync("Aveia");
        await p.ConflictAsync(PantryErrorCodes.ProductExists, HttpMethod.Patch, $"/products/{product.Id}", """{"name":"aveia"}""");
    }

    [Fact]
    public async Task Delete_needs_empty_stock_hides_the_product_and_can_be_restored()
    {
        var p = await api.NewPantryAsync();
        var product = await p.CreateProductAsync("Granola");
        await p.AddAsync(product.Id, Pack(1));
        var item = await p.OkAsync<ShoppingItemResponse>(HttpMethod.Post, "/shopping-list", new AddShoppingItemRequest(product.Id));
        await p.ConflictAsync(PantryErrorCodes.ProductHasStock, HttpMethod.Delete, $"/products/{product.Id}");

        await p.ConsumeAsync(product.Id, 1, QuantityUnit.Package);
        await p.DeleteProductAsync(product.Id);

        Assert.Empty(await p.GetAsync<List<ProductSummary>>("/products"));
        Assert.Empty((await p.GetAsync<ShoppingList>("/shopping-list")).Items);
        foreach (var (method, path, body) in new (HttpMethod, string, object?)[]
                 {
                     (HttpMethod.Get, $"/products/{product.Id}", null),
                     (HttpMethod.Delete, $"/products/{product.Id}", null),
                     (HttpMethod.Patch, $"/products/{product.Id}", "{}"),
                     (HttpMethod.Post, "/stock/add", new AddStockRequest(Pack(2), product.Id)),
                     (HttpMethod.Post, "/shopping-list", new AddShoppingItemRequest(product.Id)),
                     (HttpMethod.Patch, $"/shopping-list/{item.Id}", """{"status":"open"}"""),
                 })
            await p.FailAsync(HttpStatusCode.NotFound, PantryErrorCodes.NotFound, method, path, body);

        Assert.Equal("Granola", (await p.OkAsync<ProductSummary>(HttpMethod.Post, $"/products/{product.Id}/restore")).Name);
        await p.OkAsync<ProductSummary>(HttpMethod.Post, $"/products/{product.Id}/restore");
        Assert.Single(await p.GetAsync<List<ProductSummary>>("/products"));
    }

    [Fact]
    public async Task Minimum_in_packages()
    {
        var p = await api.NewPantryAsync();
        var product = await p.CreateProductAsync("Molho", min: 3, minUnit: QuantityUnit.Package);
        Assert.Equal((StockLevel.Out, new ToMinimum(3, null, null)), (product.Level, product.ToMinimum));

        var low = (await p.AddAsync(product.Id, Pack(1.5m, 340))).Product;
        Assert.Equal((StockLevel.Low, new ToMinimum(2, null, null)), (low.Level, low.ToMinimum));

        var ok = (await p.AddAsync(product.Id, Pack(1.5m, 340))).Product;
        Assert.Equal((StockLevel.Ok, null), (ok.Level, ok.ToMinimum));
    }

    [Fact]
    public async Task Minimum_in_content_assumes_the_last_package_that_entered()
    {
        var p = await api.NewPantryAsync();
        var product = await p.CreateProductAsync("Arroz", min: 5, minUnit: QuantityUnit.Kg);
        Assert.Equal(new ToMinimum(null, null, 5000), product.ToMinimum);

        await p.AddAsync(product.Id, Pack(1, 1, QuantityUnit.Kg));
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var last = await p.AddAsync(product.Id, Pack(1, 2, QuantityUnit.Kg));
        Assert.Equal((StockLevel.Low, new ToMinimum(1, 2000, 2000)), (last.Product.Level, last.Product.ToMinimum));

        var consumed = await p.ConsumeAsync(product.Id, 1, QuantityUnit.G);
        Assert.Equal(new ToMinimum(2, 2000, 2001), consumed.Product.ToMinimum);
        await p.RevertAsync(consumed.OperationId);

        // An undone entry was never the last package.
        var undone = await p.RevertAsync(last.OperationId);
        Assert.Equal(new ToMinimum(4, 1000, 4000), undone.Products.Single().ToMinimum);
    }

    [Fact]
    public async Task No_minimum_is_out_at_zero_and_ok_otherwise()
    {
        var p = await api.NewPantryAsync();
        var product = await p.CreateProductAsync("Mel");
        Assert.Equal((StockLevel.Out, null, ExpiryStatus.None), (product.Level, product.ToMinimum, product.Expiry));
        Assert.Equal(StockLevel.Ok, (await p.AddAsync(product.Id, Pack(0.1m))).Product.Level);
    }

    [Fact]
    public async Task List_filters_by_category_location_and_level()
    {
        var p = await api.NewPantryAsync();
        var h = p.Household;
        var shelf = Guid.NewGuid();
        await api.QueryAsync(async db =>
        {
            db.Locations.Add(new Location { Id = shelf, HouseholdId = h.Id, Name = "Prateleira" });
            return await db.SaveChangesAsync();
        });
        // "A" lives in the default location but its stock is on the shelf; "B" is out, so its default location counts.
        var a = await p.OkAsync<ProductSummary>(HttpMethod.Post, "/products",
            new CreateProductRequest("A", ContentUnit.G, CategoryId: h.CategoryId, DefaultLocationId: h.LocationId));
        await p.AddAsync(a.Id, new PackageDetails(1, LocationId: shelf));
        await p.OkAsync<ProductSummary>(HttpMethod.Post, "/products",
            new CreateProductRequest("B", ContentUnit.G, DefaultLocationId: h.LocationId));

        Assert.Equal(["A", "B"], await Names(""));
        Assert.Equal(["A"], await Names($"?categoryId={h.CategoryId}"));
        Assert.Equal(["A"], await Names($"?locationId={shelf}"));
        Assert.Equal(["B"], await Names($"?locationId={h.LocationId}"));
        Assert.Equal(["B"], await Names("?level=out"));
        Assert.Equal(["A"], await Names($"?level=ok&locationId={shelf}"));

        async Task<string[]> Names(string query) =>
            (await p.GetAsync<List<ProductSummary>>($"/products{query}")).Select(s => s.Name).ToArray();
    }

    [Fact]
    public async Task Search_matches_names_without_accents_and_receipt_text()
    {
        var p = await api.NewPantryAsync();
        await p.CreateProductAsync("Maionese de alho");
        var plain = await p.CreateProductAsync("Maionese");
        var sugar = await p.CreateProductAsync("Açúcar");
        await p.PurchaseAsync(new PurchaseLineRequest(Pack(1, 500), plain.Id, Description: "MAION HELLMANNS 500G"));
        var wrong = await p.PurchaseAsync(new PurchaseLineRequest(Pack(1), sugar.Id, Description: "SABAO PO"));
        await p.RevertAsync(wrong.Summary.OperationId);

        var results = await p.OkAsync<List<ProductSearchResult>>(HttpMethod.Post, "/products/search",
            new SearchProductsRequest(["maionese", "ACUCAR", "hellmanns 500g", "sabao", "alho maionese"]));

        Assert.Equal(["maionese", "ACUCAR", "hellmanns 500g", "sabao", "alho maionese"], results.Select(r => r.Query));
        Assert.Equal(["Maionese", "Maionese de alho"], results[0].Matches.Select(m => m.Product.Name));
        Assert.Equal((sugar.Id, ProductMatch.Name), (results[1].Matches.Single().Product.Id, results[1].Matches.Single().MatchedBy));
        Assert.Equal((plain.Id, ProductMatch.ReceiptText), (results[2].Matches.Single().Product.Id, results[2].Matches.Single().MatchedBy));
        Assert.Empty(results[3].Matches);
        Assert.Equal("Maionese de alho", results[4].Matches.Single().Product.Name);

        await p.InvalidAsync(HttpMethod.Post, "/products/search", new SearchProductsRequest([]));
        await p.InvalidAsync(HttpMethod.Post, "/products/search", new SearchProductsRequest([" "]));
    }

    [Fact]
    public async Task Detail_shows_the_last_20_movements()
    {
        var p = await api.NewPantryAsync();
        var product = await p.CreateProductAsync("Chá");
        for (var i = 1; i <= 21; i++)
        {
            api.Clock.Advance(TimeSpan.FromSeconds(1));
            await p.AddAsync(product.Id, Pack(i));
        }

        var movements = (await p.ProductAsync(product.Id)).RecentMovements;

        Assert.Equal(20, movements.Count);
        Assert.Equal((21m, 2m), (movements[0].PackagesDelta, movements[^1].PackagesDelta));
    }

    [Fact]
    public async Task Lookups_list_pantry_categories_and_locations()
    {
        var p = await api.NewPantryAsync();
        await api.QueryAsync(async db =>
        {
            db.Categories.Add(new Category { Id = Guid.NewGuid(), HouseholdId = p.Household.Id, Name = "Grãos", Type = "despensa" });
            return await db.SaveChangesAsync();
        });

        var lookups = await p.GetAsync<PantryLookups>("/lookups");

        Assert.Equal("Grãos", Assert.Single(lookups.Categories).Name);
        Assert.Equal(p.Household.LocationId, Assert.Single(lookups.Locations).Id);
    }

    [Fact]
    public async Task Database_refuses_negative_stock_and_repeated_names()
    {
        var p = await api.NewPantryAsync();
        var product = await p.CreateProductAsync("Vinagre");
        await p.AddAsync(product.Id, Pack(1));

        var negative = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => api.QueryAsync(db =>
            db.StockLots.Where(l => l.ProductId == product.Id).ExecuteUpdateAsync(s => s.SetProperty(l => l.Quantity, -1))));
        Assert.Equal("ck_stock_lots_quantity", negative.ConstraintName);

        await Assert.ThrowsAsync<DbUpdateException>(() => api.QueryAsync(async db =>
        {
            db.Products.Add(new API.Models.Pantry.Product
            {
                Id = Guid.NewGuid(), HouseholdId = p.Household.Id, Name = "VINAGRE", NormalizedName = "vinagre",
            });
            return await db.SaveChangesAsync();
        }));
    }

    [Fact]
    public async Task Deleting_the_household_deletes_its_pantry()
    {
        var p = await api.NewPantryAsync();
        await api.CreateKeyAsync(p.Household);
        var agent = new PantryClient(api, api.KeyClient((await api.CreateKeyAsync(p.Household)).Key), p.Household, false);
        var product = await p.CreateProductAsync("Azeite");
        await p.OkAsync<ShoppingItemResponse>(HttpMethod.Post, "/shopping-list", new AddShoppingItemRequest(product.Id));
        await p.PurchaseAsync(new PurchaseLineRequest(Pack(2), product.Id));
        await agent.OkAsync<StockOperationResponse>(HttpMethod.Post, "/stock/consume",
            new RemoveStockRequest(1, QuantityUnit.Package, product.Id), "k1");

        var res = await p.Http.DeleteAsync($"/api/household/{p.Household.Id}");

        Assert.Contains("\"success\":true", await res.Content.ReadAsStringAsync());
        Assert.False(await api.QueryAsync(db => db.StockMovements.AnyAsync(m => m.HouseholdId == p.Household.Id)));
        Assert.False(await api.QueryAsync(db => db.Products.AnyAsync(x => x.HouseholdId == p.Household.Id)));
    }
}
