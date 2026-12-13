using System.Net;
using HomeManager.Contracts.Pantry;
using static HomeManager.Mcp.Tests.Samples;

namespace HomeManager.Mcp.Tests;

public class WriteToolTests
{
    private static readonly StockOperationResponse s_stockResult = new(OperationId, Milk, [MilkLot]);

    [Fact]
    public async Task Purchase_sends_all_lines_in_one_request()
    {
        var api = new FakeApi().Returns("GET /lookups", Lookups).Returns("POST /purchases", Purchase);
        await using var mcp = await McpHarness.StartAsync(api);

        var (isError, text) = await mcp.CallAsync("pantry_register_purchase", new
        {
            purchasedOn = "2026-12-13",
            storeName = "Skimo",
            totalAmount = 40.5,
            receiptKey = "3526",
            closeShoppingItemIds = new[] { ItemId },
            lines = new object[]
            {
                new { productId = ProductId, quantity = 2, packageContent = 1, packageContentUnit = "l", expiresOn = "2026-12-30", location = "geladeira", unitPrice = 5.5 },
                new { newProductName = "Sorvete", newProductUnit = "ml", newProductCategory = "Laticínios", quantity = 1, totalPrice = 27.9 },
                new { description = "LAMPADA LED", quantity = 1 },
            },
        });

        Assert.False(isError, text);
        Assert.Equal(
            """{"purchasedOn":"2026-12-13","lines":[""" +
            $$"""{"package":{"quantity":2,"packageContent":1,"packageContentUnit":"l","expiresOn":"2026-12-30","locationId":"{{FridgeId}}"},"productId":"{{ProductId}}","unitPrice":5.5},""" +
            $$"""{"package":{"quantity":1},"newProduct":{"name":"Sorvete","contentUnit":"ml","categoryId":"{{DairyId}}"},"totalPrice":27.9},""" +
            """{"package":{"quantity":1},"description":"LAMPADA LED"}]""" +
            $$""","storeName":"Skimo","totalAmount":40.5,"receiptKey":"3526","closeShoppingItemIds":["{{ItemId}}"],"force":false}""",
            api.Request.Body);
        // One lookup serves every name of the call.
        Assert.Equal(2, api.Requests.Count);
        Assert.Contains($"operationId {OperationId}", text);
        Assert.Contains("numa só mensagem, não um por um:\n- \"Sorvete\": validade\n", text);
        Assert.DoesNotContain("local", text);
    }

    [Fact]
    public async Task Add_stock_maps_a_new_product()
    {
        var api = new FakeApi().Returns("GET /lookups", Lookups).Returns("POST /stock/add", s_stockResult);
        await using var mcp = await McpHarness.StartAsync(api);

        var (isError, text) = await mcp.CallAsync("pantry_add_stock", new
        {
            quantity = 2, newProductName = "Maionese", newProductUnit = "g", packageType = "pote", packageContent = 800,
            brand = "Oderich", reason = "presente", force = true,
        });

        Assert.False(isError, text);
        Assert.Equal(
            """{"package":{"quantity":2,"packageType":"pote","packageContent":800,"brand":"Oderich"},"newProduct":{"name":"Maionese","contentUnit":"g"},"reason":"presente","force":true}""",
            api.Request.Body);
        Assert.Contains($"Entrada registrada. operationId {OperationId}", text);
    }

    [Fact]
    public async Task Unknown_places_and_categories_do_not_stop_new_stock()
    {
        var api = new FakeApi()
            .Returns("GET /lookups", new PantryLookups([], [new(FridgeId, "Geladeira")]))
            .Returns("POST /stock/add", s_stockResult)
            .Returns("POST /purchases", Purchase);
        await using var mcp = await McpHarness.StartAsync(api);
        var item = new { quantity = 1, newProductName = "Sorvete", newProductUnit = "ml", newProductCategory = "Sobremesas", location = "Freezer" };

        var stock = await mcp.CallAsync("pantry_add_stock", item);
        var purchase = await mcp.CallAsync("pantry_register_purchase", new { purchasedOn = "2026-12-10", lines = new[] { item, item } });

        foreach (var (isError, text) in new[] { stock, purchase })
        {
            Assert.False(isError, text);
            Assert.Contains("Não registre de novo", text);
            Assert.Single(text.Split('\n'), "- Categoria \"Sobremesas\". Opções válidas: nada cadastrado");
            Assert.Single(text.Split('\n'), "- Local \"Freezer\". Opções válidas: \"Geladeira\"");
        }
        var writes = api.Requests.Where(request => request.Body is not null).ToList();
        Assert.Equal(2, writes.Count);
        Assert.All(writes, write => Assert.DoesNotContain("Id\"", write.Body));
    }

    [Fact]
    public async Task Unknown_place_still_refuses_a_lot_correction()
    {
        var api = new FakeApi().Returns("GET /lookups", Lookups);
        await using var mcp = await McpHarness.StartAsync(api);

        var (isError, text) = await mcp.CallAsync("pantry_correct_lot", new { lotId = LotId, location = "Freezer" });

        Assert.True(isError);
        Assert.Contains("Nada foi gravado", text);
        Assert.Single(api.Requests);
    }

    [Theory]
    [InlineData("pantry_consume", "consume")]
    [InlineData("pantry_discard", "discard")]
    public async Task Removing_stock_maps_product_or_lot(string tool, string path)
    {
        var api = new FakeApi().Returns($"POST /stock/{path}", s_stockResult);
        await using var mcp = await McpHarness.StartAsync(api);

        await mcp.CallAsync(tool, new { quantity = 300, unit = "ml", productId = ProductId });
        await mcp.CallAsync(tool, new { quantity = 0.5, unit = "package", lotId = LotId, reason = "bolo" });

        Assert.Equal(
            [
                $$"""{"quantity":300,"unit":"ml","productId":"{{ProductId}}","force":false}""",
                $$"""{"quantity":0.5,"unit":"package","lotId":"{{LotId}}","reason":"bolo","force":false}""",
            ],
            api.Requests.Select(request => request.Body));
    }

    [Theory]
    [InlineData("""{"quantity":3}""", """{"quantity":3}""")]
    [InlineData("""{"quantity":0,"reason":"contagem"}""", """{"quantity":0,"reason":"contagem"}""")]
    [InlineData("""{"expiresOn":"2026-12-20","brand":null}""", """{"expiresOn":"2026-12-20"}""")]
    [InlineData("""{"packageContent":1.5,"packageContentUnit":"l"}""", """{"packageContent":1.5,"packageContentUnit":"l"}""")]
    [InlineData("""{"clear":["packageContent"]}""", """{"packageContent":null}""")]
    [InlineData("""{"brand":"Itambe","clear":["expiresOn","location"]}""", """{"expiresOn":null,"locationId":null,"brand":"Itambe"}""")]
    public async Task Correct_lot_omits_absent_fields_and_sends_null_only_to_clear(string arguments, string expectedBody)
    {
        var api = new FakeApi().Returns($"PATCH /lots/{LotId}", new UpdateLotResponse(MilkLot, OperationId));
        await using var mcp = await McpHarness.StartAsync(api);

        var (isError, text) = await mcp.CallAsync("pantry_correct_lot", Arguments(arguments, ("lotId", LotId)));

        Assert.False(isError, text);
        Assert.Equal(expectedBody, api.Request.Body);
        Assert.Contains($"operationId {OperationId}", text);
    }

    [Theory]
    [InlineData("""{"minQuantity":2,"minUnit":"package"}""", """{"minQuantity":2,"minUnit":"package"}""")]
    [InlineData("""{"name":"Farinha","category":null,"notes":null}""", """{"name":"Farinha"}""")]
    [InlineData("""{"clear":["minimum","category","defaultLocation","notes"]}""",
        """{"minQuantity":null,"minUnit":null,"categoryId":null,"defaultLocationId":null,"notes":null}""")]
    public async Task Update_product_omits_absent_fields_and_sends_null_only_to_clear(string arguments, string expectedBody)
    {
        var api = new FakeApi().Returns($"PATCH /products/{ProductId}", Milk);
        await using var mcp = await McpHarness.StartAsync(api);

        var (isError, text) = await mcp.CallAsync("pantry_update_product", Arguments(arguments, ("productId", ProductId)));

        Assert.False(isError, text);
        Assert.Equal(expectedBody, api.Request.Body);
    }

    [Fact]
    public async Task Update_product_resolves_names()
    {
        var api = new FakeApi().Returns("GET /lookups", Lookups).Returns($"PATCH /products/{ProductId}", Milk);
        await using var mcp = await McpHarness.StartAsync(api);

        await mcp.CallAsync("pantry_update_product", new { productId = ProductId, category = "laticínios", defaultLocation = "geladeira" });

        Assert.Equal($$"""{"categoryId":"{{DairyId}}","defaultLocationId":"{{FridgeId}}"}""", api.Request.Body);
    }

    [Theory]
    [InlineData("pantry_correct_lot", "lotId", """{"reason":"x"}""", "Nenhuma mudança")]
    [InlineData("pantry_correct_lot", "lotId", """{"brand":"A","clear":["brand"]}""", "Escolha um dos dois")]
    [InlineData("pantry_update_product", "productId", "{}", "Nenhuma mudança")]
    [InlineData("pantry_add_stock", "productId", """{"quantity":1,"newProductUnit":"g"}""", "newProductName")]
    [InlineData("pantry_consume", "productId", """{"quantity":1,"unit":"xicara"}""", "Parâmetros inválidos")]
    [InlineData("pantry_consume", "productId", """{"unit":"g"}""", "quantity")]
    [InlineData("pantry_correct_lot", "lotId", """{"expiresOn":"20/12/2026"}""", "Parâmetros inválidos")]
    public async Task Unusable_arguments_are_explained_without_calling_the_api(string tool, string idName, string arguments, string expected)
    {
        var api = new FakeApi();
        await using var mcp = await McpHarness.StartAsync(api);

        var (isError, text) = await mcp.CallAsync(tool, Arguments(arguments, (idName, Guid.NewGuid())));

        Assert.True(isError);
        Assert.Contains(expected, text);
        Assert.Empty(api.Requests);
    }

    [Fact]
    public async Task Undo_posts_to_the_operation()
    {
        var api = new FakeApi().Returns($"POST /operations/{OperationId}/revert", new RevertResponse(Guid.NewGuid(), OperationId, [Milk]));
        await using var mcp = await McpHarness.StartAsync(api);

        var (isError, text) = await mcp.CallAsync("pantry_undo", new { operationId = OperationId });

        Assert.False(isError, text);
        Assert.Null(api.Request.Body);
        Assert.Contains($"Operação {OperationId} desfeita", text);
    }

    [Fact]
    public async Task Shopping_list_add_and_remove()
    {
        var api = new FakeApi()
            .Returns("POST /shopping-list", ListItem)
            .Answers($"DELETE /shopping-list/{ItemId}", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        await using var mcp = await McpHarness.StartAsync(api);

        var added = await mcp.CallAsync("shopping_list_add", new { productId = ProductId, quantity = 2, unit = "package", note = "desnatado" });
        var removed = await mcp.CallAsync("shopping_list_remove", new { itemId = ItemId });

        Assert.Equal($$"""{"productId":"{{ProductId}}","requestedQuantity":2,"requestedUnit":"package","note":"desnatado"}""", api.Requests[0].Body);
        Assert.Contains($"itemId {ItemId}", added.Text);
        Assert.False(removed.IsError, removed.Text);
        Assert.All(api.Requests, request => Assert.NotNull(request.IdempotencyKey));
    }

    private static Dictionary<string, object?> Arguments(string json, (string Name, Guid Value) id)
    {
        var arguments = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object?>>(json)!;
        arguments[id.Name] = id.Value;
        return arguments;
    }
}
