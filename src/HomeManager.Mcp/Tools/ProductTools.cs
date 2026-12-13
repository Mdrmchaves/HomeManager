using System.ComponentModel;
using HomeManager.Contracts.Pantry;
using HomeManager.Mcp.Api;
using ModelContextProtocol.Server;

namespace HomeManager.Mcp.Tools;

[McpServerToolType]
internal sealed class ProductTools(PantryApiClient api)
{
    [McpServerTool(Name = "pantry_find_products", Title = "Buscar produtos", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("""
        Find pantry products by name and see how much is left of each. Returns the productId that the other product tools need.
        Use it for "tem leite?" or "quanto tem de arroz?", and ALWAYS before a write, to get ids and avoid creating a product that already exists.
        Search several products in one call, one query per product. It also matches the original text of past receipts.
        Do not use it for "o que está faltando?" or "o que vai vencer?": that is pantry_get_alerts.
        Next: if several products match, ask the person which one. For lots and expiry dates, call pantry_get_product.
        """)]
    public async Task<string> FindProducts(
        [Description("One short product name per item, e.g. [\"leite\", \"maionese\"]. Use the generic name, without brand or size.")]
        string[] queries,
        CancellationToken ct = default)
    {
        var results = await api.QueryAsync<IReadOnlyList<ProductSearchResult>>("products/search", new SearchProductsRequest(queries), ct);
        return string.Join("\n\n", results.Select(RenderSearchResult));
    }

    private static string RenderSearchResult(ProductSearchResult result) =>
        result.Matches.Count == 0
            ? $"Nenhum produto encontrado para {PtText.Quote(result.Query)}."
            : PtText.List($"Resultados para {PtText.Quote(result.Query)}:", result.Matches.Select(match =>
                PtText.Product(match.Product) + (match.MatchedBy == ProductMatch.ReceiptText ? " | achado pelo texto de uma nota" : "")));
}
