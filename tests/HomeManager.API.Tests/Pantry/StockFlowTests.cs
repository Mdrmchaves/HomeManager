using System.Net;
using HomeManager.API.Tests.Infrastructure;
using HomeManager.Contracts.Pantry;
using Microsoft.EntityFrameworkCore;
using static HomeManager.API.Tests.Pantry.PantryTestSupport;

namespace HomeManager.API.Tests.Pantry;

[Collection(ApiCollection.Name)]
public sealed class StockFlowTests(ApiFactory api)
{
    [Fact]
    public async Task Purchase_consume_revert_keeps_ledger_and_lots_in_step()
    {
        var p = await api.NewPantryAsync();
        var rice = await p.CreateProductAsync("Arroz");
        var purchase = await p.PurchaseAsync(new PurchaseLineRequest(Pack(2, 5, QuantityUnit.Kg), rice.Id));

        var consumed = await p.ConsumeAsync(rice.Id, 1.5m, QuantityUnit.Kg);
        Assert.Equal((1.7m, 8500m), (consumed.Product.TotalPackages, consumed.Product.TotalContent));
        await p.AssertLedgerMatchesAsync();

        // The purchase cannot be undone while the consumption stands.
        await p.ConflictAsync(PantryErrorCodes.NotRevertible, HttpMethod.Post, $"/operations/{purchase.Summary.OperationId}/revert");

        var undo = await p.RevertAsync(consumed.OperationId);
        Assert.Equal(consumed.OperationId, undo.RevertedOperationId);
        Assert.Equal(2m, undo.Products.Single().TotalPackages);

        var voided = await p.RevertAsync(purchase.Summary.OperationId);
        Assert.Equal(StockLevel.Out, voided.Products.Single().Level);
        Assert.True((await p.GetAsync<PurchaseDetail>($"/purchases/{purchase.Summary.Id}")).Summary.Voided);
        await p.AssertLedgerMatchesAsync();

        var detail = await p.ProductAsync(rice.Id);
        Assert.Empty(detail.Lots);
        Assert.Equal(4, detail.RecentMovements.Count);
        Assert.Equal(2, detail.RecentMovements.Count(m => m.Type == MovementType.Revert && !m.Reverted));
        Assert.Equal(2, detail.RecentMovements.Count(m => m.Type != MovementType.Revert && m.Reverted));

        await p.ConflictAsync(PantryErrorCodes.AlreadyReverted, HttpMethod.Post, $"/operations/{consumed.OperationId}/revert");
        await p.ConflictAsync(PantryErrorCodes.AlreadyReverted, HttpMethod.Post, $"/operations/{purchase.Summary.OperationId}/revert");
        await p.ConflictAsync(PantryErrorCodes.NotRevertible, HttpMethod.Post, $"/operations/{undo.OperationId}/revert");
    }

    [Fact]
    public async Task Consumption_takes_the_first_to_expire_and_lots_without_date_last()
    {
        var p = await api.NewPantryAsync();
        var milk = await p.CreateProductAsync("Leite", ContentUnit.Ml);
        var undated = (await p.AddAsync(milk.Id, Pack(1, 1, QuantityUnit.L))).AffectedLots.Single();
        var late = (await p.AddAsync(milk.Id, Pack(2, 1, QuantityUnit.L, Today.AddDays(30)))).AffectedLots.Single();
        var early = (await p.AddAsync(milk.Id, Pack(1, 1, QuantityUnit.L, Today.AddDays(3)))).AffectedLots.Single();

        // 300 ml of a 1 l package: 0.3 of the lot that expires first.
        var first = await p.ConsumeAsync(milk.Id, 300, QuantityUnit.Ml);
        Assert.Equal((early.Id, 0.7m), (first.AffectedLots.Single().Id, first.AffectedLots.Single().Quantity));
        Assert.Equal(ExpiryStatus.ExpiringSoon, first.Product.Expiry);

        // 1.2 l empties it and takes the rest from the next one.
        var second = await p.ConsumeAsync(milk.Id, 1.2m, QuantityUnit.L);
        Assert.Equal([(early.Id, 0m), (late.Id, 1.5m)], second.AffectedLots.Select(l => (l.Id, l.Quantity)));
        Assert.Equal(LotStatus.Depleted, second.AffectedLots[0].Status);
        Assert.Equal(Today.AddDays(30), second.Product.NextExpiresOn);

        var third = await p.ConsumeAsync(milk.Id, 2m, QuantityUnit.Package);
        Assert.Equal([(late.Id, 0m), (undated.Id, 0.5m)], third.AffectedLots.Select(l => (l.Id, l.Quantity)));

        var undone = await p.RevertAsync(second.OperationId);
        Assert.Equal(1.7m, undone.Products.Single().TotalPackages);
        await p.AssertLedgerMatchesAsync();
    }

    [Fact]
    public async Task Undated_lots_leave_in_entry_order()
    {
        var p = await api.NewPantryAsync();
        var salt = await p.CreateProductAsync("Sal");
        var first = (await p.AddAsync(salt.Id, Pack(1))).AffectedLots.Single();
        api.Clock.Advance(TimeSpan.FromMinutes(5));
        await p.AddAsync(salt.Id, Pack(1));

        var consumed = await p.ConsumeAsync(salt.Id, 1, QuantityUnit.Package);

        Assert.Equal(first.Id, consumed.AffectedLots.Single().Id);
    }

    [Fact]
    public async Task Removing_what_is_shown_empties_the_lot_despite_rounding()
    {
        var p = await api.NewPantryAsync();
        var mayo = await p.CreateProductAsync("Maionese");
        await p.AddAsync(mayo.Id, Pack(1, 475));

        for (var i = 0; i < 4; i++)
            await p.ConsumeAsync(mayo.Id, 100, QuantityUnit.G);
        var left = (await p.ProductAsync(mayo.Id)).Summary;
        Assert.Equal((75m, 0.158m), (left.TotalContent, left.TotalPackages));

        var byContent = await p.ConsumeAsync(mayo.Id, 75, QuantityUnit.G);
        Assert.Equal((StockLevel.Out, 0m), (byContent.Product.Level, byContent.Product.TotalPackages));

        await p.RevertAsync(byContent.OperationId);
        var byPackage = await p.ConsumeAsync(mayo.Id, 0.158m, QuantityUnit.Package);
        Assert.Equal(LotStatus.Depleted, byPackage.AffectedLots.Single().Status);
        await p.AssertLedgerMatchesAsync();
    }

    [Fact]
    public async Task Chosen_lot_is_used_and_discard_is_recorded_as_such()
    {
        var p = await api.NewPantryAsync();
        var egg = await p.CreateProductAsync("Ovo", ContentUnit.Un);
        await p.AddAsync(egg.Id, Pack(1, 12, expiresOn: Today.AddDays(2)));
        var chosen = (await p.AddAsync(egg.Id, Pack(1, 30, expiresOn: Today.AddDays(20)))).AffectedLots.Single();

        var op = await p.OkAsync<StockOperationResponse>(HttpMethod.Post, "/stock/discard",
            new RemoveStockRequest(3, QuantityUnit.Un, LotId: chosen.Id, Reason: "quebrou"));

        Assert.Equal((chosen.Id, 0.9m), (op.AffectedLots.Single().Id, op.AffectedLots.Single().Quantity));
        var movement = (await p.ProductAsync(egg.Id)).RecentMovements.Single(m => m.OperationId == op.OperationId);
        Assert.Equal((MovementType.Discard, "quebrou", -0.1m, ChangeSource.Manual),
            (movement.Type, movement.Reason, movement.PackagesDelta, movement.Source));
        Assert.StartsWith("User ", movement.ActorName);
    }

    [Fact]
    public async Task Units_are_converted_and_incompatible_ones_refused()
    {
        var p = await api.NewPantryAsync();
        var flour = await p.CreateProductAsync("Farinha", ContentUnit.G, 1.5m, QuantityUnit.Kg);
        Assert.Equal((1500m, QuantityUnit.G), (flour.MinQuantity, flour.MinUnit));

        var lot = (await p.AddAsync(flour.Id, Pack(1, 0.8m, QuantityUnit.Kg))).AffectedLots.Single();
        Assert.Equal(800m, lot.PackageContent);
        Assert.Equal(500m, (await p.AddAsync(flour.Id, Pack(1, 500))).AffectedLots.Single().PackageContent);

        const string incompatible = PantryErrorCodes.IncompatibleUnit;
        await p.InvalidAsync(HttpMethod.Post, "/stock/consume", new RemoveStockRequest(1, QuantityUnit.Ml, flour.Id), incompatible);
        await p.InvalidAsync(HttpMethod.Post, "/stock/consume", new RemoveStockRequest(1, QuantityUnit.Un, LotId: lot.Id), incompatible);
        await p.InvalidAsync(HttpMethod.Post, "/stock/add", new AddStockRequest(Pack(1, 1, QuantityUnit.L), flour.Id), incompatible);
        await p.InvalidAsync(HttpMethod.Post, "/products", new CreateProductRequest("Suco", ContentUnit.Ml, 1, QuantityUnit.Kg), incompatible);
        await p.InvalidAsync(HttpMethod.Post, "/stock/add", new AddStockRequest(Pack(1, 1, QuantityUnit.Package), flour.Id));
    }

    [Fact]
    public async Task Unknown_package_content_counts_packages_only()
    {
        var p = await api.NewPantryAsync();
        var beans = await p.CreateProductAsync("Feijão");
        await p.AddAsync(beans.Id, Pack(1, 1, QuantityUnit.Kg, Today.AddDays(10)));
        var summary = (await p.AddAsync(beans.Id, Pack(2))).Product;
        Assert.Equal((3m, 1000m, true), (summary.TotalPackages, summary.TotalContent, summary.HasUnknownContent));

        // The known lot is enough for 400 g; going past it reaches the unknown one.
        await p.ConsumeAsync(beans.Id, 400, QuantityUnit.G);
        await p.ConflictAsync(PantryErrorCodes.UnknownPackageContent, HttpMethod.Post, "/stock/consume",
            new RemoveStockRequest(700, QuantityUnit.G, beans.Id));
        Assert.Equal(2.6m, (await p.ProductAsync(beans.Id)).Summary.TotalPackages);
        Assert.Equal(1m, (await p.ConsumeAsync(beans.Id, 1.6m, QuantityUnit.Package)).Product.TotalPackages);

        // In "un" a package without content is one unit.
        var egg = await p.CreateProductAsync("Ovo", ContentUnit.Un);
        var eggs = await p.AddAsync(egg.Id, Pack(6));
        Assert.Equal((6m, false, 1m), (eggs.Product.TotalContent, eggs.Product.HasUnknownContent, eggs.AffectedLots.Single().PackageContent));
    }

    [Fact]
    public async Task Insufficient_stock_consumes_nothing_and_says_how_much_there_is()
    {
        var p = await api.NewPantryAsync();
        var oil = await p.CreateProductAsync("Óleo", ContentUnit.Ml);
        var lot = (await p.AddAsync(oil.Id, Pack(2, 900))).AffectedLots.Single();

        var error = await p.ConflictAsync(PantryErrorCodes.InsufficientStock, HttpMethod.Post, "/stock/consume",
            new RemoveStockRequest(2, QuantityUnit.L, oil.Id));
        Assert.Contains("available 1800 ml", error.Message);
        Assert.Equal(2m, (await p.ProductAsync(oil.Id)).Summary.TotalPackages);

        await p.ConsumeAsync(oil.Id, 2, QuantityUnit.Package);
        await p.ConflictAsync(PantryErrorCodes.InsufficientStock, HttpMethod.Post, "/stock/consume",
            new RemoveStockRequest(1, QuantityUnit.Package, LotId: lot.Id));
    }

    [Fact]
    public async Task Add_with_new_product_creates_both_or_nothing()
    {
        var p = await api.NewPantryAsync();
        var request = new AddStockRequest(
            Pack(1, 395, expiresOn: Today.AddDays(-1)), NewProduct: new CreateProductRequest(" Leite condensado ", ContentUnit.G));

        await p.ConflictAsync(PantryErrorCodes.ExpiredOnEntry, HttpMethod.Post, "/stock/add", request);
        Assert.Empty(await p.GetAsync<List<ProductSummary>>("/products"));

        var res = await p.SendAsync(HttpMethod.Post, "/stock/add", request with { Force = true });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var product = Assert.Single(await p.GetAsync<List<ProductSummary>>("/products"));
        Assert.Equal(("Leite condensado", ExpiryStatus.Expired), (product.Name, product.Expiry));
    }

    [Fact]
    public async Task Today_is_the_day_in_utc_minus_3()
    {
        var p = await api.NewPantryAsync();
        var product = await p.CreateProductAsync("Iogurte");
        // 01:00 UTC on the 16th is still the 15th at home.
        api.Clock.SetUtcNow(new DateTimeOffset(2026, 6, 16, 1, 0, 0, TimeSpan.Zero));

        var op = await p.OkAsync<StockOperationResponse>(HttpMethod.Post, "/stock/add",
            new AddStockRequest(Pack(1, expiresOn: Today), product.Id));

        Assert.Equal((Today, ExpiryStatus.ExpiringSoon), (op.AffectedLots.Single().EnteredOn, op.AffectedLots.Single().Expiry));
    }

    [Fact]
    public async Task Lot_correction_records_an_adjustment_and_null_clears_fields()
    {
        var p = await api.NewPantryAsync();
        var product = await p.CreateProductAsync("Café");
        var lot = (await p.AddAsync(product.Id, new PackageDetails(3, "pacote", 500, Brand: "Pilão",
            ExpiresOn: Today.AddDays(40), LocationId: p.Household.LocationId))).AffectedLots.Single();
        Assert.StartsWith("Local ", lot.LocationName);

        var cleared = await p.OkAsync<UpdateLotResponse>(HttpMethod.Patch, $"/lots/{lot.Id}",
            """{"expiresOn":null,"locationId":null,"brand":null}""");
        Assert.Null(cleared.OperationId);
        Assert.Equal((null, null, null, "pacote", 3m),
            (cleared.Lot.ExpiresOn, cleared.Lot.LocationId, cleared.Lot.Brand, cleared.Lot.PackageType, cleared.Lot.Quantity));

        // Sending the current quantity is not a change.
        Assert.Null((await p.OkAsync<UpdateLotResponse>(HttpMethod.Patch, $"/lots/{lot.Id}", """{"quantity":3}""")).OperationId);

        var zero = await p.OkAsync<UpdateLotResponse>(HttpMethod.Patch, $"/lots/{lot.Id}",
            """{"quantity":0,"packageType":"sachê","reason":"contagem"}""");
        Assert.Equal((LotStatus.Depleted, "sachê"), (zero.Lot.Status, zero.Lot.PackageType));

        // Only the quantity comes back.
        await p.RevertAsync(zero.OperationId!.Value);
        var after = (await p.ProductAsync(product.Id)).Lots.Single();
        Assert.Equal((3m, "sachê"), (after.Quantity, after.PackageType));
        await p.AssertLedgerMatchesAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await p.SendAsync(HttpMethod.Patch, $"/lots/{lot.Id}", """{"quantity":null}""")).StatusCode);
        await p.InvalidAsync(HttpMethod.Patch, $"/lots/{lot.Id}", """{"quantity":-1}""");
    }

    [Fact]
    public async Task Package_content_can_be_corrected_without_touching_the_ledger()
    {
        var p = await api.NewPantryAsync();
        var flour = await p.CreateProductAsync("Farinha");
        var entry = await p.AddAsync(flour.Id, Pack(2));
        var lot = $"/lots/{entry.AffectedLots.Single().Id}";

        var known = await p.OkAsync<UpdateLotResponse>(HttpMethod.Patch, lot, """{"packageContent":0.8,"packageContentUnit":"kg"}""");
        Assert.Equal((null, 2m, 800m, ContentUnit.G),
            (known.OperationId, known.Lot.Quantity, known.Lot.PackageContent, known.Lot.ContentUnit));
        var detail = await p.ProductAsync(flour.Id);
        Assert.Equal((1600m, false), (detail.Summary.TotalContent, detail.Summary.HasUnknownContent));
        Assert.Single(detail.RecentMovements);

        await p.InvalidAsync(HttpMethod.Patch, lot, """{"packageContentUnit":"kg"}""");
        await p.InvalidAsync(HttpMethod.Patch, lot, """{"packageContent":null,"packageContentUnit":"kg"}""");
        await p.InvalidAsync(HttpMethod.Patch, lot, """{"packageContent":1,"packageContentUnit":"package"}""");
        await p.InvalidAsync(HttpMethod.Patch, lot, """{"packageContent":0}""");
        await p.InvalidAsync(HttpMethod.Patch, lot, """{"packageContent":1,"packageContentUnit":"l"}""", PantryErrorCodes.IncompatibleUnit);

        // Undoing a quantity correction sent together leaves the content alone.
        var both = await p.OkAsync<UpdateLotResponse>(HttpMethod.Patch, lot, """{"quantity":1,"packageContent":900}""");
        Assert.Equal(1800m, (await p.RevertAsync(both.OperationId!.Value)).Products.Single().TotalContent);

        Assert.Null((await p.OkAsync<UpdateLotResponse>(HttpMethod.Patch, lot, """{"packageContent":null}""")).Lot.PackageContent);

        var egg = await p.CreateProductAsync("Ovo", ContentUnit.Un);
        var eggs = (await p.AddAsync(egg.Id, Pack(1, 12))).AffectedLots.Single();
        Assert.Equal(1m, (await p.OkAsync<UpdateLotResponse>(HttpMethod.Patch, $"/lots/{eggs.Id}", """{"packageContent":null}""")).Lot.PackageContent);
    }

    [Fact]
    public async Task Entry_partly_used_cannot_be_undone()
    {
        var p = await api.NewPantryAsync();
        var product = await p.CreateProductAsync("Açúcar");
        var entry = await p.AddAsync(product.Id, Pack(2));
        await p.ConsumeAsync(product.Id, 1, QuantityUnit.Package);

        await p.ConflictAsync(PantryErrorCodes.NotRevertible, HttpMethod.Post, $"/operations/{entry.OperationId}/revert");
    }

    [Fact]
    public async Task Undo_does_not_bring_stock_back_to_a_deleted_product()
    {
        var p = await api.NewPantryAsync();
        var product = await p.CreateProductAsync("Aveia");
        await p.AddAsync(product.Id, Pack(1));
        var consumed = await p.ConsumeAsync(product.Id, 1, QuantityUnit.Package);
        await p.DeleteProductAsync(product.Id);

        var error = await p.ConflictAsync(PantryErrorCodes.NotRevertible, HttpMethod.Post, $"/operations/{consumed.OperationId}/revert");
        Assert.Equal(product.Id, error.ExistingId);

        await p.OkAsync<ProductSummary>(HttpMethod.Post, $"/products/{product.Id}/restore");
        Assert.Equal(1m, (await p.RevertAsync(consumed.OperationId)).Products.Single().TotalPackages);
    }

    [Fact]
    public async Task Alerts_split_products_by_level_and_lots_by_expiry()
    {
        var p = await api.NewPantryAsync();
        var gone = await p.CreateProductAsync("Acabou");
        var low = await p.CreateProductAsync("Baixo", min: 3, minUnit: QuantityUnit.Package);
        await p.AddAsync(low.Id, Pack(1, expiresOn: Today.AddDays(-1)));
        await p.AddAsync(low.Id, Pack(1, expiresOn: Today.AddDays(7)));
        var fine = await p.CreateProductAsync("Normal");
        await p.AddAsync(fine.Id, Pack(1, expiresOn: Today.AddDays(8)));

        var week = await p.GetAsync<PantryAlerts>("/alerts");
        Assert.Equal(gone.Id, Assert.Single(week.Out).Id);
        Assert.Equal(low.Id, Assert.Single(week.Low).Id);
        Assert.Equal(Today.AddDays(-1), Assert.Single(week.Expired).Lot.ExpiresOn);
        Assert.Equal(("Baixo", Today.AddDays(7)), (Assert.Single(week.ExpiringSoon).ProductName, week.ExpiringSoon[0].Lot.ExpiresOn));

        Assert.Equal(2, (await p.GetAsync<PantryAlerts>("/alerts?expiringWithinDays=8")).ExpiringSoon.Count);
        await p.InvalidAsync(HttpMethod.Get, "/alerts?expiringWithinDays=-1");
    }

    [Fact]
    public async Task Concurrent_consumption_never_oversells()
    {
        var p = await api.NewPantryAsync();
        var product = await p.CreateProductAsync("Cerveja", ContentUnit.Un);
        await p.AddAsync(product.Id, Pack(5));

        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => p.SendAsync(HttpMethod.Post, "/stock/consume",
            new RemoveStockRequest(1, QuantityUnit.Package, product.Id, Force: true))));

        Assert.Equal(5, results.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(5, results.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(0m, (await p.ProductAsync(product.Id)).Summary.TotalPackages);
        await p.AssertLedgerMatchesAsync();
    }

    [Theory]
    [InlineData("/stock/consume", """{"quantity":1,"productId":"PRODUCT"}""")] // unit missing
    [InlineData("/stock/consume", """{"unit":"package","productId":"PRODUCT"}""")] // quantity missing
    [InlineData("/stock/consume", """{"quantity":1,"unit":"pound","productId":"PRODUCT"}""")]
    [InlineData("/stock/consume", """{"quantity":1,"unit":0,"productId":"PRODUCT"}""")]
    [InlineData("/stock/consume", """{"quantity":0,"unit":"package","productId":"PRODUCT"}""")]
    [InlineData("/stock/consume", """{"quantity":0.0001,"unit":"package","productId":"PRODUCT"}""")]
    [InlineData("/stock/consume", """{"quantity":9999999,"unit":"package","productId":"PRODUCT"}""")]
    [InlineData("/stock/consume", """{"quantity":1,"unit":"package"}""")]
    [InlineData("/stock/consume", """{"quantity":1,"unit":"package","productId":"PRODUCT","lotId":"PRODUCT"}""")]
    [InlineData("/stock/consume", "null")]
    [InlineData("/stock/add", """{"productId":"PRODUCT"}""")]
    [InlineData("/stock/add", """{"package":null,"productId":"PRODUCT"}""")]
    [InlineData("/stock/add", """{"package":{"quantity":1}}""")]
    [InlineData("/stock/add", """{"package":{"quantity":1},"productId":"PRODUCT","newProduct":{"name":"x","contentUnit":"g"}}""")]
    [InlineData("/stock/add", """{"package":{"quantity":1},"newProduct":{"name":"x"}}""")] // contentUnit missing
    [InlineData("/stock/add", """{"package":{"quantity":1,"expiresOn":"31/12/2026"},"productId":"PRODUCT"}""")]
    public async Task Invalid_stock_request_returns_400_and_changes_nothing(string path, string json)
    {
        var p = await api.NewPantryAsync();
        var product = await p.CreateProductAsync("Produto");
        await p.AddAsync(product.Id, Pack(1));

        var res = await p.SendAsync(HttpMethod.Post, path, json.Replace("PRODUCT", product.Id.ToString()));

        Assert.True(res.StatusCode == HttpStatusCode.BadRequest, $"{(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        Assert.Equal(1, await api.QueryAsync(db => db.StockMovements.CountAsync(m => m.HouseholdId == p.Household.Id)));
    }
}
