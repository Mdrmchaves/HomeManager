extern alias mcp;

using System.IO.Pipelines;
using System.Text.Json;
using System.Text.RegularExpressions;
using HomeManager.API.Tests.Infrastructure;
using mcp::HomeManager.Mcp;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Xunit.Abstractions;

namespace HomeManager.API.Tests.Pantry;

/// <summary>The real MCP server calling the real API with an API key: both sides of docs/pantry-contract.md at once.</summary>
[Collection(ApiCollection.Name)]
public sealed class McpEndToEndTests(ApiFactory api, ITestOutputHelper output) : IAsyncLifetime
{
    private PantryClient m_owner = null!;
    private ServiceProvider m_services = null!;
    private Task m_server = null!;
    private McpClient m_client = null!;

    public async Task InitializeAsync()
    {
        m_owner = await api.NewPantryAsync();
        var key = await api.CreateKeyAsync(m_owner.Household);

        var toServer = new Pipe();
        var toClient = new Pipe();
        var services = new ServiceCollection();
        services.AddLogging();
        services
            .AddPantryMcpServer(new McpSettings { ApiUrl = new Uri("https://localhost"), ApiKey = key.Key }, api.Server.CreateHandler())
            .WithStreamServerTransport(toServer.Reader.AsStream(), toClient.Writer.AsStream());
        m_services = services.BuildServiceProvider();
        m_server = m_services.GetRequiredService<McpServer>().RunAsync();
        m_client = await McpClient.CreateAsync(new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream()));
    }

    public async Task DisposeAsync()
    {
        await m_client.DisposeAsync();
        await m_services.DisposeAsync();
        await m_server;
    }

    [Fact]
    public async Task Purchase_is_completed_consumed_and_undone()
    {
        var purchase = await OkAsync("pantry_register_purchase", new
        {
            purchasedOn = "2026-06-15",
            storeName = "Skimo",
            lines = new object[]
            {
                new { quantity = 1, newProductName = "Sorvete", newProductUnit = "ml", description = "SORV CREME", totalPrice = 27.90 },
                new { quantity = 2, newProductName = "Maionese", newProductUnit = "g", packageType = "sachê", packageContent = 800 },
                new { quantity = 1, newProductName = "Maionese", newProductUnit = "g", packageType = "pote", packageContent = 475 },
                new { quantity = 1, description = "Lâmpada" },
            },
        });
        Assert.Contains("Skimo", purchase);

        // The receipt text finds the product.
        var iceCream = Id("productId", await OkAsync("pantry_find_products", new { queries = new[] { "sorv creme" } }));
        var lot = Id("lotId", await OkAsync("pantry_get_product", new { productId = iceCream }));

        // Its size was not given, so it cannot be used in ml until somebody says it.
        await FailAsync("pantry_consume", new { productId = iceCream, quantity = 300, unit = "ml" });
        await OkAsync("pantry_correct_lot", new { lotId = lot, packageContent = 1.5, packageContentUnit = "l" });
        var consumed = await OkAsync("pantry_consume", new { productId = iceCream, quantity = 300, unit = "ml" });
        Assert.Contains("1200 ml", consumed);

        Assert.Contains("1500 ml", await OkAsync("pantry_undo", new { operationId = Id("operationId", consumed) }));

        // The two package sizes are two lots of one product.
        var found = await OkAsync("pantry_find_products", new { queries = new[] { "maionese" } });
        Assert.Contains("2075 g", found);
        Assert.Single(Regex.Matches(found, "productId"));

        await OkAsync("purchases_get_history", new { store = "skimo" });
        await m_owner.AssertLedgerMatchesAsync();
    }

    [Fact]
    public async Task Minimum_drives_the_shopping_list_and_the_alerts()
    {
        var flour = Id("productId", await OkAsync("pantry_add_stock", new
        {
            quantity = 1.5, newProductName = "Farinha", newProductUnit = "g", packageContent = 1, packageContentUnit = "kg", expiresOn = "2026-06-18",
        }));
        await OkAsync("pantry_update_product", new { productId = flour, minQuantity = 4, minUnit = "kg" });

        var alerts = await OkAsync("pantry_get_alerts");
        Assert.Contains("Farinha", alerts);
        Assert.Contains("2026-06-18", alerts);
        Assert.Contains("3 embalagens de 1000 g para o mínimo", await OkAsync("shopping_list_get"));

        var bulb = await OkAsync("shopping_list_add", new { text = "Lâmpada" });
        await OkAsync("shopping_list_add", new { productId = flour, quantity = 2, unit = "package" });
        await OkAsync("shopping_list_remove", new { itemId = Id("itemId", bulb) });
        var list = await OkAsync("shopping_list_get");
        Assert.DoesNotContain("Lâmpada", list);
        Assert.Contains("pedido: 2 embalagens | 3 embalagens de 1000 g para o mínimo", list);
    }

    [Fact]
    public async Task Refusals_tell_the_agent_what_to_do()
    {
        var milk = new { quantity = 1, newProductName = "Leite", newProductUnit = "ml", packageContent = 1000 };
        var id = Id("productId", await OkAsync("pantry_add_stock", milk));

        await FailAsync("pantry_add_stock", new { quantity = 2, newProductName = "leite", newProductUnit = "ml" });
        await FailAsync("pantry_consume", new { productId = id, quantity = 5, unit = "package" });
        await FailAsync("pantry_add_stock", new { quantity = 1, productId = id, expiresOn = "2026-01-01" });

        var spoiled = new { productId = id, quantity = 0.5, unit = "package", reason = "azedou" };
        await OkAsync("pantry_discard", spoiled);
        await FailAsync("pantry_discard", spoiled);
        await OkAsync("pantry_discard", new { productId = id, quantity = 0.5, unit = "package", reason = "azedou", force = true });
        Assert.Contains("azedou", await OkAsync("pantry_get_product", new { productId = id }));
        await m_owner.AssertLedgerMatchesAsync();
    }

    private async Task<string> OkAsync(string tool, object? arguments = null)
    {
        var (isError, text) = await CallAsync(tool, arguments);
        Assert.False(isError, text);
        return text;
    }

    private async Task FailAsync(string tool, object arguments)
    {
        var (isError, text) = await CallAsync(tool, arguments);
        Assert.True(isError, text);
    }

    private async Task<(bool IsError, string Text)> CallAsync(string tool, object? arguments)
    {
        var json = JsonSerializer.SerializeToElement(arguments ?? new { }, JsonSerializerOptions.Web);
        var result = await m_client.CallToolAsync(tool, json.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value));
        var text = ((TextContentBlock)result.Content.Single()).Text;
        output.WriteLine($"> {tool} {json}\n{text}\n");
        return (result.IsError == true, text);
    }

    private static Guid Id(string name, string text) => Guid.Parse(Regex.Match(text, $"{name} ([0-9a-f-]{{36}})").Groups[1].Value);
}
