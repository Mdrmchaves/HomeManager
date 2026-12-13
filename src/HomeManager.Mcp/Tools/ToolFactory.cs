using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace HomeManager.Mcp.Tools;

/// <summary>
/// Creates the tools the way the SDK's WithTools&lt;T&gt; does, which has no option to adjust the generated schemas.
/// </summary>
internal static class ToolFactory
{
    private static readonly Type[] s_toolTypes =
        [typeof(ProductTools), typeof(StockTools), typeof(PurchaseTools), typeof(ShoppingListTools)];

    public static IEnumerable<McpServerTool> CreateAll()
    {
        var options = new McpServerToolCreateOptions
        {
            SerializerOptions = CreateJsonOptions(),
            SchemaCreateOptions = new AIJsonSchemaCreateOptions { TransformSchemaNode = (_, schema) => WithoutNull(schema) },
        };

        return
            from type in s_toolTypes
            from method in type.GetMethods()
            where method.IsDefined(typeof(McpServerToolAttribute))
            select McpServerTool.Create(method, request => ActivatorUtilities.CreateInstance(request.Services!, type), options);
    }

    /// <summary>
    /// The SDK defaults would advertise enums as "Package" and "Ml". First converter wins, so this one makes the
    /// tool schemas use the same camelCase values as the descriptions and the API.
    /// </summary>
    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(McpJsonUtilities.DefaultOptions)
        {
            // Same reason as PantryMcpServer.RejectUnknownArguments, for the fields of each purchase line.
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        };
        options.Converters.Insert(0, new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        return options;
    }

    /// <summary>
    /// Advertises an optional parameter as simply not required, instead of as ["string", "null"], which some model
    /// providers reject. Only the schema changes: an explicit null is still accepted and means "not given".
    /// </summary>
    private static JsonNode WithoutNull(JsonNode schema)
    {
        if (schema is not JsonObject node)
            return schema;

        if (node["type"] is JsonArray types)
            node["type"] = types.Select(type => type!.GetValue<string>()).Single(type => type != "null");
        if (node["enum"] is JsonArray values)
            values.RemoveAll(value => value is null);
        if (node.TryGetPropertyValue("default", out var defaultValue) && defaultValue is null)
            node.Remove("default");
        return node;
    }
}
