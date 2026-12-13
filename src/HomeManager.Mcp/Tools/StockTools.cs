using System.ComponentModel;
using HomeManager.Contracts;
using HomeManager.Contracts.Pantry;
using HomeManager.Mcp.Api;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace HomeManager.Mcp.Tools;

[McpServerToolType]
internal sealed class StockTools(PantryApiClient api)
{
    [McpServerTool(Name = "pantry_add_stock", Title = "Adicionar ao estoque", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description($"""
        Add stock that was NOT bought: first inventory of the pantry, a gift, something homemade ("ganhei 2 potes de mel", "já tinha 3 pacotes de arroz").
        Do not use it for purchases ("comprei...", a receipt, anything with a price or a store): that is pantry_register_purchase.
        Do not use it to fix a wrong count: that is pantry_correct_lot.
        {Describe.ConfirmFirst}
        Before: pantry_find_products. Pass either productId or newProductName, never both. One call per lot: packages of different sizes or expiry dates are different lots.
        Next: keep the operationId for pantry_undo.
        """)]
    public async Task<string> AddStock(
        [Description(Describe.PackageQuantity)] decimal quantity,
        [Description(Describe.ProductId)] Guid? productId = null,
        [Description(Describe.NewProductName)] string? newProductName = null,
        [Description(Describe.NewProductUnit)] ContentUnit? newProductUnit = null,
        [Description(Describe.NewProductCategory)] string? newProductCategory = null,
        [Description(Describe.PackageType)] string? packageType = null,
        [Description(Describe.PackageContent)] decimal? packageContent = null,
        [Description(Describe.PackageContentUnit)] QuantityUnit? packageContentUnit = null,
        [Description(Describe.Brand)] string? brand = null,
        [Description(Describe.Barcode)] string? barcode = null,
        [Description(Describe.ExpiresOn)] DateOnly? expiresOn = null,
        [Description(Describe.Location)] string? location = null,
        [Description(Describe.Reason)] string? reason = null,
        [Description(Describe.Force)] bool force = false,
        CancellationToken ct = default)
    {
        var lookups = new Lookups(api, ct);
        var request = new AddStockRequest(
            new PackageDetails(quantity, packageType, packageContent, packageContentUnit, brand, barcode, expiresOn, await lookups.LocationIdAsync(location)),
            productId,
            await RequestMapping.NewProductAsync(lookups, newProductName, newProductUnit, newProductCategory),
            reason,
            force);

        return Render("Entrada registrada", await api.WriteAsync<StockOperationResponse>(HttpMethod.Post, "stock/add", request, ct));
    }

    [McpServerTool(Name = "pantry_consume", Title = "Registrar consumo", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description($"""
        Record that something was used or finished: "usei 300 ml de leite", "acabou o café", "abri e terminei um pacote de macarrão".
        Do not use it for food that spoiled, expired or was thrown away: that is pantry_discard.
        Do not use it when the recorded count was simply wrong: that is pantry_correct_lot.
        {Describe.ConfirmFirst}
        Before: pantry_find_products. For "acabou", pass the whole remaining stock: quantity = the number of packages shown, unit = package.
        Pass productId to take from the lot that expires first, or lotId (from pantry_get_product) when the person says which package. Never both.
        Next: keep the operationId for pantry_undo. If the product ran out, offer shopping_list_add.
        """)]
    public Task<string> Consume(
        [Description("How much was used, in the given unit. Fractions are fine: 0.5 package is half a package.")] decimal quantity,
        [Description("package to count packages; g, kg, ml, l or un to measure content. Must match how the product is measured.")] QuantityUnit unit,
        [Description(Describe.ProductId)] Guid? productId = null,
        [Description("lotId returned by pantry_get_product, to take from a specific lot.")] Guid? lotId = null,
        [Description(Describe.Reason)] string? reason = null,
        [Description(Describe.Force)] bool force = false,
        CancellationToken ct = default) =>
        RemoveAsync("stock/consume", "Consumo registrado", new RemoveStockRequest(quantity, unit, productId, lotId, reason, force), ct);

    [McpServerTool(Name = "pantry_discard", Title = "Registrar descarte", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description($"""
        Record that something was thrown away because it spoiled, expired or broke: "o iogurte venceu, joguei fora", "a alface estragou".
        Do not use it for what was eaten or used: that is pantry_consume. An expired product that is still in the pantry was not discarded: ask first.
        {Describe.ConfirmFirst}
        Before: pantry_get_alerts or pantry_get_product to get the lotId. Prefer lotId, since usually one specific package spoiled. With productId, the lot that expires first is taken. Never both.
        Next: keep the operationId for pantry_undo.
        """)]
    public Task<string> Discard(
        [Description("How much was thrown away, in the given unit. Fractions are fine: 0.5 package is half a package.")] decimal quantity,
        [Description("package to count packages; g, kg, ml, l or un to measure content. Must match how the product is measured.")] QuantityUnit unit,
        [Description(Describe.ProductId)] Guid? productId = null,
        [Description("lotId returned by pantry_get_alerts or pantry_get_product.")] Guid? lotId = null,
        [Description(Describe.Reason)] string? reason = null,
        [Description(Describe.Force)] bool force = false,
        CancellationToken ct = default) =>
        RemoveAsync("stock/discard", "Descarte registrado", new RemoveStockRequest(quantity, unit, productId, lotId, reason, force), ct);

    [McpServerTool(Name = "pantry_correct_lot", Title = "Corrigir lote", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description($"""
        Fix what is recorded about one lot: packages left, expiry date, storage place, brand or package type.
        Use it when the record is wrong or incomplete: "na verdade são 3", "a validade é 20/12", "mudei a farinha para o armário".
        Do not use it for normal use (pantry_consume) or waste (pantry_discard): those keep the history right.
        {Describe.ConfirmFirst}
        Before: pantry_get_product to get the lotId. Pass only what changes; everything else stays as it is.
        Next: only a change of quantity returns an operationId and can be undone with pantry_undo. To revert other fields, call this again with the old values.
        """)]
    public async Task<string> CorrectLot(
        [Description("lotId returned by pantry_get_product, pantry_get_alerts or pantry_register_purchase.")] Guid lotId,
        [Description("The right number of packages left now, not the difference. 0 means the lot is empty.")] decimal? quantity = null,
        [Description("The right expiry date, YYYY-MM-DD.")] DateOnly? expiresOn = null,
        [Description("Name of the new storage place, e.g. \"Geladeira\". An unknown name returns the valid ones.")] string? location = null,
        [Description(Describe.Brand)] string? brand = null,
        [Description(Describe.PackageType)] string? packageType = null,
        [Description("Fields to erase, e.g. [\"expiresOn\"] for something that does not expire. Passing null to a field does not erase it.")] LotField[]? clear = null,
        [Description(Describe.Reason)] string? reason = null,
        CancellationToken ct = default)
    {
        var request = new UpdateLotRequest
        {
            Quantity = quantity is { } packages ? packages : default(Optional<decimal>),
            ExpiresOn = RequestMapping.Patch(expiresOn, LotField.ExpiresOn, clear),
            LocationId = RequestMapping.Patch(await new Lookups(api, ct).LocationIdAsync(location), LotField.Location, clear),
            Brand = RequestMapping.Patch(brand, LotField.Brand, clear),
            PackageType = RequestMapping.Patch(packageType, LotField.PackageType, clear),
            Reason = reason,
        };
        if (request == new UpdateLotRequest { Reason = reason })
            throw new McpException("Nenhuma mudança informada; nada foi gravado. Passe ao menos um campo para corrigir ou apagar.");

        var result = await api.WriteAsync<UpdateLotResponse>(HttpMethod.Patch, $"lots/{lotId}", request, ct);
        return $"Lote corrigido. {PtText.Lot(result.Lot)}\n" + (result.OperationId is { } operationId
            ? $"operationId {operationId} (pantry_undo desfaz só a mudança de quantidade)"
            : "Sem operationId: a quantidade não mudou. Para voltar atrás, corrija de novo com os valores antigos.");
    }

    [McpServerTool(Name = "pantry_undo", Title = "Desfazer operação", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description($"""
        Undo one whole operation: a purchase, an entry, a consumption, a discard or a quantity correction. Use it for "errei", "desfaz isso", "não era esse".
        Undoing a purchase removes everything it added to stock and reopens the shopping list items it closed.
        It does not undo shopping list changes, product changes or an earlier undo.
        {Describe.ConfirmFirst}
        Before: take the operationId from the write that was wrong. If it is no longer in the conversation, find it with pantry_get_product or purchases_get_history.
        Next: if the person wanted something different, record it the right way now.
        """)]
    public async Task<string> Undo(
        [Description("operationId returned by a write tool, pantry_get_product or purchases_get_history.")] Guid operationId,
        CancellationToken ct = default)
    {
        var result = await api.WriteAsync<RevertResponse>(HttpMethod.Post, $"operations/{operationId}/revert", null, ct);
        var header = $"Operação {result.RevertedOperationId} desfeita.";
        return result.Products.Count == 0 ? header : PtText.List($"{header} Como ficou:", result.Products.Select(PtText.Product));
    }

    private async Task<string> RemoveAsync(string path, string done, RemoveStockRequest request, CancellationToken ct) =>
        Render(done, await api.WriteAsync<StockOperationResponse>(HttpMethod.Post, path, request, ct));

    private static string Render(string done, StockOperationResponse result) =>
        $"{done}. operationId {result.OperationId}\nComo ficou: {PtText.Product(result.Product)}\n" +
        PtText.List("Lotes afetados:", result.AffectedLots.Select(lot => PtText.Lot(lot, result.Product.ContentUnit)));
}

internal enum LotField { ExpiresOn, Location, Brand, PackageType }
