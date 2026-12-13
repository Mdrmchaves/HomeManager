using System.ComponentModel;
using HomeManager.Contracts.Pantry;
using HomeManager.Mcp.Api;
using ModelContextProtocol.Server;

namespace HomeManager.Mcp.Tools;

[McpServerToolType]
internal sealed class ShoppingListTools(PantryApiClient api)
{
    [McpServerTool(Name = "shopping_list_get", Title = "Ver lista de compras", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("""
        Show the shopping list: what people asked for, plus suggestions for products below their minimum and how much is missing.
        Use it for "o que preciso comprar?" or "me manda a lista", before adding or removing an item, and before registering a purchase, to see which items it closes.
        Suggestions are calculated on the spot and are not on the list: they have no itemId and cannot be removed. To stop one, change the product's minimum.
        Next: itemId goes to shopping_list_remove, or to closeShoppingItemIds in pantry_register_purchase.
        """)]
    public async Task<string> GetShoppingList(CancellationToken ct = default)
    {
        var list = await api.GetAsync<ShoppingList>("shopping-list", ct);

        var items = list.Items.Count == 0 ? "A lista não tem pedidos." : PtText.List("Pedidos:", list.Items.Select(PtText.ShoppingItem));
        return list.Suggestions.Count == 0
            ? items
            : $"{items}\n\n{PtText.List("Sugestões (abaixo do mínimo, ainda fora da lista):", list.Suggestions.Select(PtText.Product))}";
    }
}
