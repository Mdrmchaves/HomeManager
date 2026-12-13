namespace HomeManager.Mcp.Tests;

public class UnknownArgumentTests
{
    [Fact]
    public async Task Misspelled_argument_is_refused_before_calling_the_api()
    {
        var api = new FakeApi();
        await using var mcp = await McpHarness.StartAsync(api);

        var (isError, text) = await mcp.CallAsync("shopping_list_add", new { text = "Pilha", requestedQuantity = 2 });

        Assert.True(isError);
        Assert.Contains("parâmetro desconhecido: requestedQuantity", text);
        Assert.Contains("quantity, unit", text);
        Assert.Empty(api.Requests);
    }

    [Fact]
    public async Task Misspelled_field_of_a_purchase_line_is_refused_before_calling_the_api()
    {
        var api = new FakeApi();
        await using var mcp = await McpHarness.StartAsync(api);

        var (isError, text) = await mcp.CallAsync("pantry_register_purchase", new
        {
            purchasedOn = "2026-12-13",
            lines = new[] { new { quantity = 1, description = "Sorvete", price = 27.90 } },
        });

        Assert.True(isError);
        Assert.Contains("price", text);
        Assert.Empty(api.Requests);
    }
}
