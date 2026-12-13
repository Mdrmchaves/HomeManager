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
        Use it for "o que preciso comprar?" or "me manda a lista", before changing the list, and before registering a purchase.
        Suggestions are calculated, not stored: they have no itemId and cannot be removed. To stop one, change the minimum with pantry_update_product.
        """)]
    public async Task<string> GetShoppingList(CancellationToken ct = default)
    {
        var list = await api.GetAsync<ShoppingList>("shopping-list", ct);

        var items = list.Items.Count == 0 ? "A lista não tem pedidos." : PtText.List("Pedidos:", list.Items.Select(PtText.ShoppingItem));
        return list.Suggestions.Count == 0
            ? items
            : $"{items}\n\n{PtText.List("Sugestões (abaixo do mínimo, ainda fora da lista):", list.Suggestions.Select(PtText.Product))}";
    }

    [McpServerTool(Name = "shopping_list_add", Title = "Pôr na lista de compras", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description($"""
        Put one item on the shopping list: "põe leite na lista", "precisamos de detergente".
        Not for something already bought: that is pantry_register_purchase.
        {Describe.ConfirmFirst} An explicit request to put it on the list is already the confirmation.
        Before: pantry_find_products. If the product exists, pass productId, so that buying it closes the item. Otherwise pass text, without creating a product. Never both.
        """)]
    public async Task<string> AddShoppingItem(
        [Description(Describe.ProductId)] Guid? productId = null,
        [Description("What to buy when it is not a pantry product, e.g. \"pilha AA\".")] string? text = null,
        [Description("If the person said it. Requires unit.")] decimal? quantity = null,
        [Description("package counts packages; the others measure content.")] QuantityUnit? unit = null,
        [Description("Detail for whoever shops, e.g. \"sem lactose\".")] string? note = null,
        CancellationToken ct = default)
    {
        var request = new AddShoppingItemRequest(productId, text, quantity, unit, note);
        var item = await api.WriteAsync<ShoppingItemResponse>(HttpMethod.Post, "shopping-list", request, ct);
        return $"Adicionado à lista: {PtText.ShoppingItem(item)}\nSem operationId: para voltar atrás, use shopping_list_remove com o itemId.";
    }

    [McpServerTool(Name = "shopping_list_remove", Title = "Tirar da lista de compras", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description($"""
        Take one item off the shopping list without buying it: "tira o leite da lista", "não precisa mais de detergente".
        Not for something that was bought: pantry_register_purchase closes the item.
        {Describe.ConfirmFirst} An explicit request to take it off is already the confirmation, if only one item matches.
        pantry_undo does not cover this: to go back, use shopping_list_add.
        """)]
    public async Task<string> RemoveShoppingItem(
        [Description("From shopping_list_get or shopping_list_add.")] Guid itemId,
        CancellationToken ct = default)
    {
        await api.DeleteAsync($"shopping-list/{itemId}", ct);
        return $"Item {itemId} tirado da lista. Sem operationId: para voltar atrás, use shopping_list_add.";
    }
}
