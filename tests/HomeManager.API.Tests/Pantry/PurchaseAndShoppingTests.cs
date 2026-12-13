using System.Net;
using HomeManager.API.Tests.Infrastructure;
using HomeManager.Contracts.Pantry;
using Microsoft.EntityFrameworkCore;
using static HomeManager.API.Tests.Pantry.PantryTestSupport;

namespace HomeManager.API.Tests.Pantry;

[Collection(ApiCollection.Name)]
public sealed class PurchaseAndShoppingTests(ApiFactory api)
{
    private const string Purchases = "/purchases";
    private const string List = "/shopping-list";

    [Fact]
    public async Task Purchase_records_every_line_and_stocks_the_ones_with_a_product()
    {
        var p = await api.NewPantryAsync();
        var known = await p.CreateProductAsync("Arroz");
        var mayo = new CreateProductRequest("Maionese", ContentUnit.G, DefaultLocationId: p.Household.LocationId);
        var request = new RegisterPurchaseRequest(Today.AddDays(-2),
        [
            new(new PackageDetails(2, "sachê", 800, Brand: "Hellmann's", ExpiresOn: Today.AddDays(60)), NewProduct: mayo, UnitPrice: 12.5m),
            new(new PackageDetails(1, "pote", 475), NewProduct: mayo with { Name = " maionese" }, TotalPrice: 9.9m),
            new(Pack(1), known.Id, Description: "ARROZ T1"),
            new(Pack(1, 2, QuantityUnit.Kg), Description: "SABAO EM PO"),
        ], "Mercado", 44.8m);

        var res = await p.SendAsync(HttpMethod.Post, Purchases, request);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var purchase = Assert.Single((await p.GetAsync<PagedResult<PurchaseDetail>>(Purchases)).Items);

        Assert.Equal((Today.AddDays(-2), "Mercado", 44.8m, "BRL", 4, ChangeSource.Manual, false),
            (purchase.Summary.PurchasedOn, purchase.Summary.StoreName, purchase.Summary.TotalAmount, purchase.Summary.Currency,
                purchase.Summary.LineCount, purchase.Summary.Source, purchase.Summary.Voided));
        Assert.Equal(["Maionese", "Maionese", "Arroz", "SABAO EM PO"], purchase.Lines.Select(l => l.Name));
        Assert.Equal(purchase.Lines[0].ProductId, purchase.Lines[1].ProductId);
        Assert.Equal((null, null, 2000m), (purchase.Lines[3].ProductId, purchase.Lines[3].LotId, purchase.Lines[3].PackageContent));
        Assert.Equal([], purchase.Lines[0].MissingFields);
        Assert.Equal(["expiresOn"], purchase.Lines[1].MissingFields);
        Assert.Equal(["expiresOn", "packageContent", "locationId"], purchase.Lines[2].MissingFields);
        Assert.Equal([], purchase.Lines[3].MissingFields);
        Assert.Equal([ContentUnit.G, ContentUnit.G, ContentUnit.G, null], purchase.Lines.Select(l => l.ContentUnit));

        var lots = (await p.ProductAsync(purchase.Lines[0].ProductId!.Value)).Lots;
        Assert.Equal([800m, 475m], lots.Select(l => l.PackageContent));
        Assert.All(lots, l => Assert.Equal((Today.AddDays(-2), purchase.Summary.Id, p.Household.LocationId), (l.EnteredOn, l.PurchaseId, l.LocationId)));
        await p.AssertLedgerMatchesAsync();
    }

    [Fact]
    public async Task Filling_in_the_lot_shrinks_missing_fields_and_keeps_what_the_purchase_recorded()
    {
        var p = await api.NewPantryAsync();
        var product = await p.CreateProductAsync("Arroz");
        var purchase = await p.PurchaseAsync(new(Pack(1), product.Id), new(Pack(1, 500), product.Id));
        var (unknown, known) = (purchase.Lines[0].LotId, purchase.Lines[1].LotId);

        await p.OkAsync<UpdateLotResponse>(HttpMethod.Patch, $"/lots/{unknown}", """{"packageContent":1,"packageContentUnit":"kg"}""");
        await p.OkAsync<UpdateLotResponse>(HttpMethod.Patch, $"/lots/{known}", """{"packageContent":450,"expiresOn":"2026-12-31"}""");

        var lines = (await p.GetAsync<PurchaseDetail>($"{Purchases}/{purchase.Summary.Id}")).Lines;
        Assert.Equal([1000m, 500m], lines.Select(l => l.PackageContent));
        Assert.Equal(["expiresOn", "locationId"], lines[0].MissingFields);
        Assert.Equal(["locationId"], lines[1].MissingFields);
    }

    [Fact]
    public async Task Invalid_purchase_saves_nothing()
    {
        var p = await api.NewPantryAsync();
        var product = await p.CreateProductAsync("Arroz");
        var good = new PurchaseLineRequest(Pack(1), product.Id);
        var fresh = new CreateProductRequest("Novo", ContentUnit.G);

        foreach (var lines in new PurchaseLineRequest[][]
                 {
                     [],
                     [good, new(Pack(1))],
                     [good, new(Pack(0), product.Id)],
                     [good, new(Pack(1), product.Id, fresh)],
                     [good, new(Pack(1), NewProduct: fresh), new(Pack(1), NewProduct: fresh with { ContentUnit = ContentUnit.Ml })],
                     [good, new(Pack(1), product.Id, UnitPrice: -1)],
                     [good, new(Pack(1), product.Id, TotalPrice: 1.999m)],
                 })
            await p.InvalidAsync(HttpMethod.Post, Purchases, new RegisterPurchaseRequest(Today, lines));

        await p.InvalidAsync(HttpMethod.Post, Purchases, """{"purchasedOn":"2026-06-15","lines":null}""");
        Assert.Equal(HttpStatusCode.BadRequest, (await p.SendAsync(HttpMethod.Post, Purchases,
            $$"""{"lines":[{"package":{"quantity":1},"productId":"{{product.Id}}"}]}""")).StatusCode);
        await p.ConflictAsync(PantryErrorCodes.ExpiredOnEntry, HttpMethod.Post, Purchases,
            new RegisterPurchaseRequest(Today, [good, new(Pack(1, expiresOn: Today.AddDays(-1)), product.Id)]));
        await p.ConflictAsync(PantryErrorCodes.ProductExists, HttpMethod.Post, Purchases,
            new RegisterPurchaseRequest(Today, [good, new(Pack(1), NewProduct: new("arroz", ContentUnit.G))]));

        Assert.Equal(0, (await p.GetAsync<PagedResult<PurchaseDetail>>(Purchases)).TotalCount);
        Assert.Equal(StockLevel.Out, Assert.Single(await p.GetAsync<List<ProductSummary>>("/products")).Level);
    }

    [Fact]
    public async Task Receipt_is_imported_once_until_the_purchase_is_voided()
    {
        var p = await api.NewPantryAsync();
        var product = await p.CreateProductAsync("Arroz");
        var request = new RegisterPurchaseRequest(Today, [new(Pack(1), product.Id)], ReceiptKey: "3526", Force: true);
        var first = await p.OkAsync<PurchaseDetail>(HttpMethod.Post, Purchases, request);

        var error = await p.ConflictAsync(PantryErrorCodes.ReceiptAlreadyImported, HttpMethod.Post, Purchases, request);
        Assert.Equal(first.Summary.Id, error.ExistingId);

        await p.RevertAsync(first.Summary.OperationId);
        await p.OkAsync<PurchaseDetail>(HttpMethod.Post, Purchases, request);

        // The key only matters inside the household.
        var other = await api.NewPantryAsync();
        await other.OkAsync<PurchaseDetail>(HttpMethod.Post, Purchases,
            new RegisterPurchaseRequest(Today, [new(Pack(1), Description: "X")], ReceiptKey: "3526"));
    }

    [Fact]
    public async Task Purchase_without_stock_can_be_voided_once()
    {
        var p = await api.NewPantryAsync();
        var purchase = await p.PurchaseAsync(new PurchaseLineRequest(Pack(1), Description: "JORNAL"));

        var undo = await p.RevertAsync(purchase.Summary.OperationId);

        Assert.Empty(undo.Products);
        await p.ConflictAsync(PantryErrorCodes.AlreadyReverted, HttpMethod.Post, $"/operations/{purchase.Summary.OperationId}/revert");
        await p.ConflictAsync(PantryErrorCodes.NotRevertible, HttpMethod.Post, $"/operations/{undo.OperationId}/revert");
    }

    [Fact]
    public async Task Purchases_are_filtered_and_paged_newest_first()
    {
        var p = await api.NewPantryAsync();
        var product = await p.CreateProductAsync("Arroz");
        for (var day = 0; day < 3; day++)
            await p.OkAsync<PurchaseDetail>(HttpMethod.Post, Purchases, new RegisterPurchaseRequest(Today.AddDays(-day),
                [day == 1 ? new(Pack(1), product.Id) : new(Pack(1), Description: "X")], $"Mercado {day}", Currency: "eur"));

        Assert.Equal([0, -1, -2], await Days(""));
        Assert.Equal([-1], await Days($"?productId={product.Id}"));
        Assert.Equal([-2], await Days("?store=MERCADO 2"));
        Assert.Equal([0, -1], await Days("?from=2026-06-14"));
        Assert.Equal([-1, -2], await Days("?to=2026-06-14"));
        Assert.Equal([-2], await Days("?page=2&pageSize=2"));
        var page = await p.GetAsync<PagedResult<PurchaseDetail>>($"{Purchases}?page=2&pageSize=2");
        Assert.Equal((3, 2, 2, "EUR"), (page.TotalCount, page.Page, page.PageSize, page.Items[0].Summary.Currency));
        await p.InvalidAsync(HttpMethod.Get, $"{Purchases}?page=0");
        await p.InvalidAsync(HttpMethod.Get, $"{Purchases}?pageSize=101");

        async Task<List<int>> Days(string query) => (await p.GetAsync<PagedResult<PurchaseDetail>>(Purchases + query))
            .Items.Select(i => i.Summary.PurchasedOn.DayNumber - Today.DayNumber).ToList();
    }

    [Fact]
    public async Task Shopping_list_shows_items_and_suggests_what_is_below_the_minimum()
    {
        var p = await api.NewPantryAsync();
        var asked = await p.CreateProductAsync("Arroz", min: 2, minUnit: QuantityUnit.Package);
        var suggested = await p.CreateProductAsync("Feijão", min: 1, minUnit: QuantityUnit.Package);
        await p.CreateProductAsync("Sem mínimo");

        var res = await p.SendAsync(HttpMethod.Post, List, new AddShoppingItemRequest(asked.Id, null, 1.5m, QuantityUnit.Kg, "tipo 1"));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        api.Clock.Advance(TimeSpan.FromSeconds(1));
        var text = await p.OkAsync<ShoppingItemResponse>(HttpMethod.Post, List,
            new AddShoppingItemRequest(Text: "Pilhas", RequestedQuantity: 2, RequestedUnit: QuantityUnit.Package));
        Assert.Equal((null, null), (text.ToMinimum, text.ContentUnit));

        var list = await p.GetAsync<ShoppingList>(List);
        Assert.Equal(["Arroz", "Pilhas"], list.Items.Select(i => i.Name));
        Assert.Equal((1500m, QuantityUnit.G, new ToMinimum(2, null, null), "tipo 1", ShoppingItemStatus.Open),
            (list.Items[0].RequestedQuantity, list.Items[0].RequestedUnit, list.Items[0].ToMinimum, list.Items[0].Note, list.Items[0].Status));
        Assert.Equal(ContentUnit.G, list.Items[0].ContentUnit);
        Assert.Equal(suggested.Id, Assert.Single(list.Suggestions).Id);

        Assert.Equal(list.Items[0].Id, (await p.ConflictAsync(PantryErrorCodes.AlreadyOnList, HttpMethod.Post, List,
            new AddShoppingItemRequest(asked.Id))).ExistingId);
        Assert.Equal(text.Id, (await p.ConflictAsync(PantryErrorCodes.AlreadyOnList, HttpMethod.Post, List,
            new AddShoppingItemRequest(Text: " PILHAS "))).ExistingId);

        await p.InvalidAsync(HttpMethod.Post, List, new AddShoppingItemRequest());
        await p.InvalidAsync(HttpMethod.Post, List, new AddShoppingItemRequest(asked.Id, "x"));
        await p.InvalidAsync(HttpMethod.Post, List, new AddShoppingItemRequest(suggested.Id, RequestedQuantity: 1));
        await p.InvalidAsync(HttpMethod.Post, List,
            new AddShoppingItemRequest(suggested.Id, null, 1, QuantityUnit.L), PantryErrorCodes.IncompatibleUnit);
    }

    [Fact]
    public async Task Shopping_item_patch_and_delete()
    {
        var p = await api.NewPantryAsync();
        var item = await p.OkAsync<ShoppingItemResponse>(HttpMethod.Post, List,
            new AddShoppingItemRequest(Text: "Pilhas", RequestedQuantity: 2, RequestedUnit: QuantityUnit.Un, Note: "AA"));
        var url = $"{List}/{item.Id}";

        var cleared = await p.OkAsync<ShoppingItemResponse>(HttpMethod.Patch, url,
            """{"requestedQuantity":null,"requestedUnit":null}""");
        Assert.Equal((null, null, "AA"), (cleared.RequestedQuantity, cleared.RequestedUnit, cleared.Note));
        Assert.Null((await p.OkAsync<ShoppingItemResponse>(HttpMethod.Patch, url, """{"note":null}""")).Note);
        await p.InvalidAsync(HttpMethod.Patch, url, """{"requestedQuantity":1}""");
        Assert.Equal(HttpStatusCode.BadRequest, (await p.SendAsync(HttpMethod.Patch, url, """{"status":null}""")).StatusCode);

        await p.NoContentAsync(url);
        Assert.Equal(ShoppingItemStatus.Removed, await StatusAsync(item.Id));

        // Another open item with the same text blocks the reopening.
        var again = await p.OkAsync<ShoppingItemResponse>(HttpMethod.Post, List, new AddShoppingItemRequest(Text: "pilhas"));
        await p.ConflictAsync(PantryErrorCodes.AlreadyOnList, HttpMethod.Patch, url, """{"status":"open"}""");
        await p.OkAsync<ShoppingItemResponse>(HttpMethod.Patch, $"{List}/{again.Id}", """{"status":"bought"}""");
        Assert.Equal(ShoppingItemStatus.Open, (await p.OkAsync<ShoppingItemResponse>(HttpMethod.Patch, url, """{"status":"open"}""")).Status);
    }

    [Fact]
    public async Task Purchase_closes_items_and_voiding_reopens_them()
    {
        var p = await api.NewPantryAsync();
        var rice = await p.CreateProductAsync("Arroz");
        var beans = await p.CreateProductAsync("Feijão");
        var riceItem = await Add(new AddShoppingItemRequest(rice.Id));
        var beansItem = await Add(new AddShoppingItemRequest(beans.Id));
        var textItem = await Add(new AddShoppingItemRequest(Text: "Pilhas"));
        var untouched = await Add(new AddShoppingItemRequest(Text: "Velas"));

        var purchase = await p.OkAsync<PurchaseDetail>(HttpMethod.Post, Purchases, new RegisterPurchaseRequest(Today,
            [new(Pack(1), rice.Id), new(Pack(1), beans.Id), new(Pack(4), Description: "PILHA AA")],
            CloseShoppingItemIds: [textItem.Id, textItem.Id]));
        Assert.Equal([ShoppingItemStatus.Bought, ShoppingItemStatus.Bought, ShoppingItemStatus.Bought, ShoppingItemStatus.Open],
            [await StatusAsync(riceItem.Id), await StatusAsync(beansItem.Id), await StatusAsync(textItem.Id), await StatusAsync(untouched.Id)]);

        // Beans were asked for again in the meantime, so the old item stays closed.
        var beansAgain = await Add(new AddShoppingItemRequest(beans.Id));
        await p.RevertAsync(purchase.Summary.OperationId);

        var open = (await p.GetAsync<ShoppingList>(List)).Items.Select(i => i.Id).ToHashSet();
        Assert.Equal(new HashSet<Guid> { riceItem.Id, textItem.Id, untouched.Id, beansAgain.Id }, open);

        Task<ShoppingItemResponse> Add(AddShoppingItemRequest request) =>
            p.OkAsync<ShoppingItemResponse>(HttpMethod.Post, List, request);
    }

    private Task<ShoppingItemStatus> StatusAsync(Guid id) =>
        api.QueryAsync(db => db.ShoppingListItems.Where(i => i.Id == id).Select(i => i.Status).SingleAsync());
}
