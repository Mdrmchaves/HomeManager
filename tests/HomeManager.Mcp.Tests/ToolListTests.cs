using System.Text.Json;

namespace HomeManager.Mcp.Tests;

/// <summary>What the agent sees before calling anything.</summary>
public class ToolListTests
{
    private static readonly string[] s_readTools =
        ["pantry_find_products", "pantry_get_alerts", "pantry_get_product", "purchases_get_history", "shopping_list_get"];

    // Value: whether the tool only adds, and whether repeating it changes nothing more.
    private static readonly Dictionary<string, (bool Destructive, bool Idempotent)> s_writeTools = new()
    {
        ["pantry_add_stock"] = (false, false),
        ["pantry_consume"] = (true, false),
        ["pantry_correct_lot"] = (true, true),
        ["pantry_discard"] = (true, false),
        ["pantry_register_purchase"] = (false, false),
        ["pantry_undo"] = (true, true),
        ["pantry_update_product"] = (true, true),
        ["shopping_list_add"] = (false, false),
        ["shopping_list_remove"] = (true, true),
    };

    [Fact]
    public async Task Tools_match_the_contract_with_correct_hints()
    {
        await using var mcp = await McpHarness.StartAsync(new FakeApi());
        var tools = (await mcp.Client.ListToolsAsync()).ToDictionary(tool => tool.Name, tool => tool.ProtocolTool);

        Assert.Equal(s_readTools.Concat(s_writeTools.Keys).Order(), tools.Keys.Order());
        Assert.All(s_readTools, name => Assert.True(tools[name].Annotations!.ReadOnlyHint));
        Assert.All(s_writeTools, expected =>
        {
            var tool = tools[expected.Key];
            Assert.False(tool.Annotations!.ReadOnlyHint);
            Assert.Equal(expected.Value, (tool.Annotations.DestructiveHint, tool.Annotations.IdempotentHint));
            Assert.Contains("call only after they confirm", tool.Description);
        });
    }

    [Fact]
    public async Task Every_parameter_is_described()
    {
        await using var mcp = await McpHarness.StartAsync(new FakeApi());

        foreach (var tool in await mcp.Client.ListToolsAsync())
            AssertDescribed(tool.Name, tool.JsonSchema);
    }

    [Fact]
    public async Task Enums_are_advertised_with_the_values_the_descriptions_use()
    {
        await using var mcp = await McpHarness.StartAsync(new FakeApi());
        var tools = (await mcp.Client.ListToolsAsync()).ToDictionary(tool => tool.Name, tool => tool.JsonSchema);

        Assert.Equal(["package", "g", "kg", "ml", "l", "un"], EnumOf(tools["pantry_consume"].GetProperty("properties").GetProperty("unit")));
        Assert.Equal(["packageContent", "expiresOn", "location", "brand", "packageType"],
            EnumOf(tools["pantry_correct_lot"].GetProperty("properties").GetProperty("clear").GetProperty("items")));

        static IEnumerable<string?> EnumOf(JsonElement schema) => schema.GetProperty("enum").EnumerateArray().Select(value => value.GetString());
    }

    [Fact]
    public async Task Optional_parameters_are_not_required_and_have_a_single_type()
    {
        await using var mcp = await McpHarness.StartAsync(new FakeApi());
        var tools = (await mcp.Client.ListToolsAsync()).ToDictionary(tool => tool.Name, tool => tool.JsonSchema);

        Assert.Equal(["purchasedOn", "lines"], tools["pantry_register_purchase"].GetProperty("required").EnumerateArray().Select(name => name.GetString()));
        Assert.All(tools, tool => Assert.DoesNotContain("\"null\"", tool.Value.GetRawText()));
        Assert.All(tools, tool => Assert.DoesNotContain("\"type\":[", tool.Value.GetRawText()));
    }

    private static void AssertDescribed(string path, JsonElement schema)
    {
        if (schema.TryGetProperty("items", out var items))
            AssertDescribed($"{path}[]", items);
        if (!schema.TryGetProperty("properties", out var properties))
            return;
        foreach (var property in properties.EnumerateObject())
        {
            Assert.True(property.Value.TryGetProperty("description", out _), $"{path}.{property.Name} has no description");
            AssertDescribed($"{path}.{property.Name}", property.Value);
        }
    }
}
