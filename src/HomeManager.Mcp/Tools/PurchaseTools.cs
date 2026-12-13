using System.ComponentModel;
using HomeManager.Contracts.Pantry;
using HomeManager.Mcp.Api;
using ModelContextProtocol.Server;

namespace HomeManager.Mcp.Tools;

[McpServerToolType]
internal sealed class PurchaseTools(PantryApiClient api)
{
    [McpServerTool(Name = "purchases_get_history", Title = "Ver histórico de compras", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("""
        Show past purchases, most recent first: date, store, items and prices.
        Use it for "quanto paguei no café da última vez?", "o que compramos no Skimo em novembro?", or to find the operationId of a purchase to undo.
        Do not use it to know what is in stock now: that is pantry_find_products.
        Next: for one product, get its productId from pantry_find_products first. operationId goes to pantry_undo.
        """)]
    public async Task<string> GetHistory(
        [Description("First purchase date, YYYY-MM-DD.")] DateOnly? from = null,
        [Description("Last purchase date, YYYY-MM-DD.")] DateOnly? to = null,
        [Description("Only purchases that include this product. productId returned by pantry_find_products.")] Guid? productId = null,
        [Description("Only purchases from this store, e.g. \"Skimo\".")] string? store = null,
        [Description("Result page, starting at 1.")] int page = 1,
        CancellationToken ct = default)
    {
        var query = new QueryString().Add("from", from).Add("to", to).Add("productId", productId).Add("store", store).Add("page", page);
        var result = await api.GetAsync<PagedResult<PurchaseDetail>>($"purchases{query}", ct);

        if (result.Items.Count == 0)
            return result.TotalCount == 0 ? "Nenhuma compra encontrada." : $"A página {page} está vazia; são {result.TotalCount} compra(s) no total.";

        var text = string.Join("\n\n", result.Items.Select(PtText.Purchase));
        return result.Page * result.PageSize < result.TotalCount
            ? $"{text}\n\nMostrando {result.Items.Count} de {result.TotalCount} compras. Para ver mais, chame de novo com page = {result.Page + 1}."
            : text;
    }
}
