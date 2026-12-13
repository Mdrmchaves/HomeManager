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

    [McpServerTool(Name = "pantry_register_purchase", Title = "Registrar compra", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description($"""
        Record one purchase with all its items and put them into stock. Use it for a dictated purchase ("Sorvete - 27,90 - Skimo", "comprei 2 leites") or one read from a receipt.
        Send the whole purchase in ONE call, one line per item. The same product with different sizes or expiry dates goes in separate lines; a new product can repeat the same newProductName and unit.
        Do not use it for stock that was not bought: that is pantry_add_stock.
        {Describe.ConfirmFirst}
        Before: search all the items at once with pantry_find_products, and check shopping_list_get for items this purchase closes.
        Each line takes productId (existing), or newProductName (to create it), or neither: then it stays only in the purchase history, for things that are not pantry stock (a light bulb), and description is required.
        Never include CPF, card numbers or other personal data from the receipt.
        Next: the result says which details are missing. Ask the person for them in one message; expiry date and storage place are then filled in with pantry_correct_lot. Keep the operationId for pantry_undo.
        """)]
    public async Task<string> RegisterPurchase(
        [Description("Date of the purchase, YYYY-MM-DD. Today in Brazil if the person did not say another day.")] DateOnly purchasedOn,
        [Description("The items bought.")] PurchaseLine[] lines,
        [Description("Store name, e.g. \"Skimo\".")] string? storeName = null,
        [Description("Total paid for the whole purchase. Omit if not stated; do not add up the lines.")] decimal? totalAmount = null,
        [Description("ISO currency code, e.g. \"EUR\". Omit for the household's own currency.")] string? currency = null,
        [Description("Access key printed on a Brazilian receipt (44 digits). It stops the same receipt from being recorded twice.")] string? receiptKey = null,
        [Description("itemIds from shopping_list_get that this purchase also fulfils. Only needed for items without a productId; the others close by themselves.")] Guid[]? closeShoppingItemIds = null,
        [Description(Describe.Force)] bool force = false,
        CancellationToken ct = default)
    {
        var lookups = new Lookups(api, ct);
        var requestLines = new List<PurchaseLineRequest>();
        foreach (var line in lines)
        {
            requestLines.Add(new PurchaseLineRequest(
                new PackageDetails(line.Quantity, line.PackageType, line.PackageContent, line.PackageContentUnit, line.Brand, line.Barcode,
                    line.ExpiresOn, await lookups.LocationIdAsync(line.Location)),
                line.ProductId,
                await RequestMapping.NewProductAsync(lookups, line.NewProductName, line.NewProductUnit, line.NewProductCategory),
                line.Description,
                line.UnitPrice,
                line.TotalPrice));
        }

        var request = new RegisterPurchaseRequest(purchasedOn, requestLines, storeName, totalAmount, currency, receiptKey, closeShoppingItemIds, force);
        var purchase = await api.WriteAsync<PurchaseDetail>(HttpMethod.Post, "purchases", request, ct);

        var text = $"Compra registrada.\n{PtText.Purchase(purchase)}";
        var incomplete = purchase.Lines.Where(line => line.MissingFields.Count > 0).ToList();
        return incomplete.Count == 0
            ? text
            : $"{text}\n\n{PtText.List("Vale perguntar à pessoa, numa só mensagem:", incomplete.Select(PtText.MissingFields))}\n" +
              "Validade e local podem ser completados depois com pantry_correct_lot, usando o lotId da linha.";
    }
}

/// <summary>One item of a purchase, flat so that the agent does not have to nest objects.</summary>
internal sealed record PurchaseLine(
    [property: Description(Describe.PackageQuantity)] decimal Quantity,
    [property: Description(Describe.ProductId)] Guid? ProductId = null,
    [property: Description(Describe.NewProductName)] string? NewProductName = null,
    [property: Description(Describe.NewProductUnit)] ContentUnit? NewProductUnit = null,
    [property: Description(Describe.NewProductCategory)] string? NewProductCategory = null,
    [property: Description("The item exactly as written on the receipt, e.g. \"SORV CREME KIBON 2L\". It makes the next receipt easier to match. Required when there is neither productId nor newProductName.")]
    string? Description = null,
    [property: Description(Describe.PackageType)] string? PackageType = null,
    [property: Description(Describe.PackageContent)] decimal? PackageContent = null,
    [property: Description(Describe.PackageContentUnit)] QuantityUnit? PackageContentUnit = null,
    [property: Description(Describe.Brand)] string? Brand = null,
    [property: Description(Describe.Barcode)] string? Barcode = null,
    [property: Description(Describe.ExpiresOn)] DateOnly? ExpiresOn = null,
    [property: Description(Describe.Location)] string? Location = null,
    [property: Description("Price of one package, e.g. 27.90.")] decimal? UnitPrice = null,
    [property: Description("Price paid for the whole line, discounts included.")] decimal? TotalPrice = null);
