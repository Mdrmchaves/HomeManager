using System.ComponentModel;
using HomeManager.Contracts;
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

    [McpServerTool(Name = "pantry_update_product", Title = "Alterar produto", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description($"""
        Change a product's settings: minimum stock, name, category, default storage place or notes.
        Use it for "quero ter sempre 2 leites em casa" (minimum), "muda o nome para...", "farinha fica no armário" (default place).
        Do not use it to change how much there is or an expiry date: those belong to a lot (pantry_correct_lot).
        {Describe.ConfirmFirst}
        Before: pantry_find_products. Pass only what changes; everything else stays as it is.
        Next: pantry_undo does not cover this. To go back, call it again with the old values.
        """)]
    public async Task<string> UpdateProduct(
        [Description(Describe.ProductId)] Guid productId,
        [Description("New name, generic and without brand or size.")] string? name = null,
        [Description("Minimum to keep at home; below it, the product is suggested on the shopping list. Requires minUnit.")] decimal? minQuantity = null,
        [Description("Unit of minQuantity: package to count packages; g, kg, ml, l or un to measure content. Requires minQuantity.")] QuantityUnit? minUnit = null,
        [Description("Category name, e.g. \"Laticínios\". An unknown name returns the valid ones.")] string? category = null,
        [Description("Where this product is usually stored, e.g. \"Geladeira\". Used for new lots; existing lots do not move.")] string? defaultLocation = null,
        [Description("Free notes about the product. Replaces the current notes.")] string? notes = null,
        [Description("Fields to erase, e.g. [\"minimum\"] to stop tracking a minimum. Passing null to a field does not erase it.")] ProductField[]? clear = null,
        CancellationToken ct = default)
    {
        var lookups = new Lookups(api, ct);
        var request = new UpdateProductRequest
        {
            Name = name is null ? default(Optional<string>) : name,
            MinQuantity = RequestMapping.Patch(minQuantity, ProductField.Minimum, clear),
            MinUnit = RequestMapping.Patch(minUnit, ProductField.Minimum, clear),
            CategoryId = RequestMapping.Patch(await lookups.CategoryIdAsync(category), ProductField.Category, clear),
            DefaultLocationId = RequestMapping.Patch(await lookups.LocationIdAsync(defaultLocation), ProductField.DefaultLocation, clear),
            Notes = RequestMapping.Patch(notes, ProductField.Notes, clear),
        };
        if (request == new UpdateProductRequest())
            throw new McpException("Nenhuma mudança informada; nada foi gravado. Passe ao menos um campo para alterar ou apagar.");

        var product = await api.WriteAsync<ProductSummary>(HttpMethod.Patch, $"products/{productId}", request, ct);
        return $"Produto alterado. Sem operationId: para voltar atrás, altere de novo com os valores antigos.\nComo ficou: {PtText.Product(product)}";
    }

    private static string RenderSearchResult(ProductSearchResult result) =>
        result.Matches.Count == 0
            ? $"Nenhum produto encontrado para {PtText.Quote(result.Query)}."
            : PtText.List($"Resultados para {PtText.Quote(result.Query)}:", result.Matches.Select(match =>
                PtText.Product(match.Product) + (match.MatchedBy == ProductMatch.ReceiptText ? " | achado pelo texto de uma nota" : "")));

    private static string RenderExpiringLot(ExpiringLot item) =>
        $"{PtText.Quote(item.ProductName)} (productId {item.Lot.ProductId}) | {PtText.Lot(item.Lot)}";
}

internal enum ProductField { Minimum, Category, DefaultLocation, Notes }
