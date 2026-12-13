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
        Not for what is in stock now: that is pantry_find_products.
        """)]
    public async Task<string> GetHistory(
        [Description("First purchase date.")] DateOnly? from = null,
        [Description("Last purchase date.")] DateOnly? to = null,
        [Description("Only purchases with this product. From pantry_find_products.")] Guid? productId = null,
        [Description("Store name, e.g. \"Skimo\".")] string? store = null,
        [Description("Starts at 1.")] int page = 1,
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

    [McpServerTool(Name = "pantry_register_purchase", Title = "Registrar compra", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description($"""
        Record one whole purchase and put its items into stock, dictated ("Sorvete - 27,90 - Skimo", "comprei 2 leites") or read from a receipt.
        Not for stock that was not bought: that is pantry_add_stock.
        {Describe.ConfirmFirst}
        Before: search all the items in one pantry_find_products call, and check shopping_list_get for items this purchase closes.
        Send everything in ONE call, one line per item; different sizes or expiry dates of a product are separate lines and may repeat the same newProductName.
        Each line has productId, or newProductName, or neither: then it only goes into the purchase history (a light bulb) and needs description.
        Never include CPF, card numbers or other personal data.
        Next: ask for all the details the result lists as missing in ONE message, not one by one, then fill them in with pantry_correct_lot. A wrong price cannot be edited: pantry_undo and register again.
        """)]
    public async Task<string> RegisterPurchase(
        [Description("Today in Brazil, unless the person said another day.")] DateOnly purchasedOn,
        [Description("The items bought.")] PurchaseLine[] lines,
        [Description("E.g. \"Skimo\".")] string? storeName = null,
        [Description("Total paid. Omit if not stated; do not add up the lines.")] decimal? totalAmount = null,
        [Description("ISO code, e.g. \"EUR\". Default: the household's currency.")] string? currency = null,
        [Description("44-digit access key of a Brazilian receipt. Stops it from being recorded twice.")] string? receiptKey = null,
        [Description("From shopping_list_get. Only for items without a productId; the others close by themselves.")] Guid[]? closeShoppingItemIds = null,
        [Description(Describe.Force)] bool force = false,
        CancellationToken ct = default)
    {
        var lookups = new Lookups(api, ct);
        var requestLines = new List<PurchaseLineRequest>();
        foreach (var line in lines)
        {
            requestLines.Add(new PurchaseLineRequest(
                new PackageDetails(line.Quantity, line.PackageType, line.PackageContent, line.PackageContentUnit, line.Brand, line.Barcode,
                    line.ExpiresOn, await lookups.LocationIdOrIgnoreAsync(line.Location)),
                line.ProductId,
                await RequestMapping.NewProductAsync(lookups, line.NewProductName, line.NewProductUnit, line.NewProductCategory),
                line.Description,
                line.UnitPrice,
                line.TotalPrice));
        }

        var request = new RegisterPurchaseRequest(purchasedOn, requestLines, storeName, totalAmount, currency, receiptKey, closeShoppingItemIds, force);
        var purchase = await api.WriteAsync<PurchaseDetail>(HttpMethod.Post, "purchases", request, ct);

        var text = $"Compra registrada.\n{PtText.Purchase(purchase)}{lookups.IgnoredNote()}";
        var incomplete = purchase.Lines.Select(PtText.MissingDetails).OfType<string>().ToList();
        return incomplete.Count == 0
            ? text
            : $"{text}\n\n{PtText.List("Faltam detalhes. Pergunte todos à pessoa numa só mensagem, não um por um:", incomplete)}\n" +
              "Com a resposta, complete cada lote com pantry_correct_lot. Se a pessoa não souber, deixe como está.";
    }
}

/// <summary>One item of a purchase, flat so that the agent does not have to nest objects.</summary>
internal sealed record PurchaseLine(
    [property: Description(Describe.PackageQuantity)] decimal Quantity,
    [property: Description(Describe.ProductId)] Guid? ProductId = null,
    [property: Description(Describe.NewProductName)] string? NewProductName = null,
    [property: Description(Describe.NewProductUnit)] ContentUnit? NewProductUnit = null,
    [property: Description(Describe.NewProductCategory)] string? NewProductCategory = null,
    [property: Description("Text exactly as on the receipt, e.g. \"SORV CREME KIBON 2L\"; helps match the next one. Required without productId and newProductName.")]
    string? Description = null,
    [property: Description(Describe.PackageType)] string? PackageType = null,
    [property: Description(Describe.PackageContent)] decimal? PackageContent = null,
    [property: Description(Describe.PackageContentUnit)] QuantityUnit? PackageContentUnit = null,
    [property: Description(Describe.Brand)] string? Brand = null,
    [property: Description(Describe.Barcode)] string? Barcode = null,
    [property: Description(Describe.ExpiresOn)] DateOnly? ExpiresOn = null,
    [property: Description(Describe.Location)] string? Location = null,
    [property: Description("Price of one package.")] decimal? UnitPrice = null,
    [property: Description("Paid for the whole line, after discounts.")] decimal? TotalPrice = null);
