using System.ComponentModel;
using HomeManager.Contracts.Pantry;
using HomeManager.Mcp.Api;
using ModelContextProtocol;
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
        Without queries it lists the whole pantry, which can be filtered by category, location or level ("o que tem no freezer?").
        Do not use it for "o que está faltando?" or "o que vai vencer?": that is pantry_get_alerts.
        Next: if several products match, ask the person which one. For lots and expiry dates, call pantry_get_product.
        """)]
    public async Task<string> FindProducts(
        [Description("One short product name per item, e.g. [\"leite\", \"maionese\"]. Use the generic name, without brand or size. Omit to list the pantry.")]
        string[]? queries = null,
        [Description("Only when listing without queries: category name, e.g. \"Laticínios\".")]
        string? category = null,
        [Description("Only when listing without queries: storage place name, e.g. \"Geladeira\".")]
        string? location = null,
        [Description("Only when listing without queries: ok, low (below the minimum) or out (none left).")]
        StockLevel? level = null,
        CancellationToken ct = default)
    {
        if (queries is { Length: > 0 })
        {
            if (category is not null || location is not null || level is not null)
                throw new McpException("Use queries ou os filtros (category, location, level), não os dois juntos. Chame de novo só com um deles.");

            var results = await api.QueryAsync<IReadOnlyList<ProductSearchResult>>("products/search", new SearchProductsRequest(queries), ct);
            return string.Join("\n\n", results.Select(RenderSearchResult));
        }

        var lookups = new Lookups(api, ct);
        var query = new QueryString()
            .Add("categoryId", await lookups.CategoryIdAsync(category))
            .Add("locationId", await lookups.LocationIdAsync(location))
            .Add("level", level?.ToString().ToLowerInvariant());

        var products = await api.GetAsync<IReadOnlyList<ProductSummary>>($"products{query}", ct);
        return products.Count == 0
            ? "Nenhum produto encontrado."
            : PtText.List($"{products.Count} produto(s):", products.Select(PtText.Product));
    }

    [McpServerTool(Name = "pantry_get_product", Title = "Ver produto", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("""
        Show one product in detail: each lot (brand, package, expiry date, storage place, what is left) and the latest movements.
        Use it when the total is not enough: "qual leite vence primeiro?", "onde está a farinha?", "quem usou o café?", or to get a lotId or the operationId of a past change.
        Do not use it just to check whether something is in stock: pantry_find_products already answers that.
        Next: lotId goes to pantry_consume, pantry_discard or pantry_correct_lot; operationId goes to pantry_undo.
        """)]
    public async Task<string> GetProduct(
        [Description("productId returned by pantry_find_products.")] Guid productId,
        CancellationToken ct = default)
    {
        var product = await api.GetAsync<ProductDetail>($"products/{productId}", ct);

        var text = PtText.Product(product.Summary);
        if (product.Notes is { Length: > 0 } notes)
            text += $"\nObservações: {PtText.Quote(notes)}";
        text += "\n\n" + (product.Lots.Count == 0
            ? "Nenhum lote com estoque."
            : PtText.List("Lotes:", product.Lots.Select(lot => PtText.Lot(lot, product.Summary.ContentUnit))));
        if (product.RecentMovements.Count > 0)
            text += "\n\n" + PtText.List("Últimas movimentações:", product.RecentMovements.Select(PtText.Movement));
        return text;
    }

    [McpServerTool(Name = "pantry_get_alerts", Title = "Ver alertas", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("""
        Show what needs attention: products that ran out, products below their minimum, and lots that expired or are about to.
        Use it for "o que está acabando?", "tem alguma coisa vencendo?", or a daily summary.
        Do not use it for "o que preciso comprar?": shopping_list_get also has what people asked for.
        Next: offer to put missing products on the list (shopping_list_add) or, for expired lots, ask whether they were thrown away (pantry_discard).
        """)]
    public async Task<string> GetAlerts(
        [Description("How many days ahead counts as about to expire.")] int expiringWithinDays = 7,
        CancellationToken ct = default)
    {
        var alerts = await api.GetAsync<PantryAlerts>($"alerts{new QueryString().Add("expiringWithinDays", expiringWithinDays)}", ct);

        var sections = new List<string>();
        if (alerts.Expired.Count > 0) sections.Add(PtText.List("Vencidos:", alerts.Expired.Select(RenderExpiringLot)));
        if (alerts.ExpiringSoon.Count > 0) sections.Add(PtText.List($"Vencem em até {expiringWithinDays} dias:", alerts.ExpiringSoon.Select(RenderExpiringLot)));
        if (alerts.Out.Count > 0) sections.Add(PtText.List("Acabaram:", alerts.Out.Select(PtText.Product)));
        if (alerts.Low.Count > 0) sections.Add(PtText.List("Abaixo do mínimo:", alerts.Low.Select(PtText.Product)));
        return sections.Count == 0 ? "Nenhum alerta: nada acabou, está abaixo do mínimo ou perto de vencer." : string.Join("\n\n", sections);
    }

    private static string RenderSearchResult(ProductSearchResult result) =>
        result.Matches.Count == 0
            ? $"Nenhum produto encontrado para {PtText.Quote(result.Query)}."
            : PtText.List($"Resultados para {PtText.Quote(result.Query)}:", result.Matches.Select(match =>
                PtText.Product(match.Product) + (match.MatchedBy == ProductMatch.ReceiptText ? " | achado pelo texto de uma nota" : "")));

    private static string RenderExpiringLot(ExpiringLot item) =>
        $"{PtText.Quote(item.ProductName)} (productId {item.Lot.ProductId}) | {PtText.Lot(item.Lot)}";
}
