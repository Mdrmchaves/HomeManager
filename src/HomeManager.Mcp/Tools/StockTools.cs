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
        Add stock that was NOT bought: first inventory, a gift, something homemade ("ganhei 2 potes de mel", "já tinha 3 pacotes de arroz").
        Not for purchases ("comprei...", a receipt, a price, a store or the day it was bought): that is pantry_register_purchase. Not for a wrong count: that is pantry_correct_lot.
        {Describe.ConfirmFirst}
        Before: pantry_find_products. Pass productId or newProductName, never both. One call per lot: different sizes or expiry dates are different lots.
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
            new PackageDetails(quantity, packageType, packageContent, packageContentUnit, brand, barcode, expiresOn, await lookups.LocationIdOrIgnoreAsync(location)),
            productId,
            await RequestMapping.NewProductAsync(lookups, newProductName, newProductUnit, newProductCategory),
            reason,
            force);

        return Render("Entrada registrada", await api.WriteAsync<StockOperationResponse>(HttpMethod.Post, "stock/add", request, ct)) + lookups.IgnoredNote();
    }

    [McpServerTool(Name = "pantry_consume", Title = "Registrar consumo", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description($"""
        Record that something was used or finished: "usei 300 ml de leite", "acabou o café".
        Not for what spoiled or was thrown away: that is pantry_discard. Not for a count that was simply wrong: that is pantry_correct_lot.
        {Describe.ConfirmFirst}
        Before: pantry_find_products. For "acabou", pass all that is left: quantity = packages shown, unit = package.
        Pass productId to take from the lot that expires first, or lotId when the person says which package. Never both.
        Next: if the product ran out, offer shopping_list_add.
        """)]
    public Task<string> Consume(
        [Description(Describe.RemovedQuantity)] decimal quantity,
        [Description(Describe.RemovedUnit)] QuantityUnit unit,
        [Description(Describe.ProductId)] Guid? productId = null,
        [Description("From pantry_get_product.")] Guid? lotId = null,
        [Description(Describe.Reason)] string? reason = null,
        [Description(Describe.Force)] bool force = false,
        CancellationToken ct = default) =>
        RemoveAsync("stock/consume", "Consumo registrado", new RemoveStockRequest(quantity, unit, productId, lotId, reason, force), ct);

    [McpServerTool(Name = "pantry_discard", Title = "Registrar descarte", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description($"""
        Record that something was thrown away because it spoiled, expired or broke: "o iogurte venceu, joguei fora", "a alface estragou".
        Not for what was eaten or used: that is pantry_consume. Expired but still in the pantry is not discarded: ask first.
        {Describe.ConfirmFirst}
        Before: get the lotId from pantry_get_alerts or pantry_get_product, since usually one specific package spoiled. With productId instead, the lot that expires first is taken. Never both.
        """)]
    public Task<string> Discard(
        [Description(Describe.RemovedQuantity)] decimal quantity,
        [Description(Describe.RemovedUnit)] QuantityUnit unit,
        [Description(Describe.ProductId)] Guid? productId = null,
        [Description("From pantry_get_alerts or pantry_get_product.")] Guid? lotId = null,
        [Description(Describe.Reason)] string? reason = null,
        [Description(Describe.Force)] bool force = false,
        CancellationToken ct = default) =>
        RemoveAsync("stock/discard", "Descarte registrado", new RemoveStockRequest(quantity, unit, productId, lotId, reason, force), ct);

    [McpServerTool(Name = "pantry_correct_lot", Title = "Corrigir lote", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description($"""
        Fix or complete what is recorded about one lot: packages left, package size, expiry date, place, brand or package type.
        Use it for "na verdade são 3", "o sorvete era de 1,5 litro" (packageContent 1.5, packageContentUnit l), "a validade é 20/12", "mudei a farinha para o armário", and for details missing after a purchase.
        Not for normal use (pantry_consume) or waste (pantry_discard): those keep the history right. Not for a wrong price: pantry_undo the purchase and register it again.
        {Describe.ConfirmFirst}
        Pass only what changes. Only a change of quantity returns an operationId; to revert other fields, call this again with the old values.
        """)]
    public async Task<string> CorrectLot(
        [Description("From pantry_get_product, pantry_get_alerts or pantry_register_purchase.")] Guid lotId,
        [Description("Packages left now, not the difference. 0 empties the lot.")] decimal? quantity = null,
        [Description("Size of each package: 1.5 for \"era de 1,5 litro\".")] decimal? packageContent = null,
        [Description(Describe.PackageContentUnit)] QuantityUnit? packageContentUnit = null,
        [Description(Describe.ExpiresOn)] DateOnly? expiresOn = null,
        [Description("New storage place name, e.g. \"Geladeira\".")] string? location = null,
        [Description(Describe.Brand)] string? brand = null,
        [Description(Describe.PackageType)] string? packageType = null,
        [Description("Fields to erase, e.g. [\"expiresOn\"]. Passing null does not erase.")] LotField[]? clear = null,
        [Description(Describe.Reason)] string? reason = null,
        CancellationToken ct = default)
    {
        var request = new UpdateLotRequest
        {
            Quantity = quantity is { } packages ? packages : default(Optional<decimal>),
            PackageContent = RequestMapping.Patch(packageContent, LotField.PackageContent, clear),
            // Not cleared with the size: an omitted unit already means the product's own.
            PackageContentUnit = packageContentUnit is null ? default(Optional<QuantityUnit?>) : packageContentUnit,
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
        Undo one whole operation: a purchase, an entry, a consumption, a discard or a quantity correction. Use it for "errei", "desfaz isso".
        Undoing a purchase also removes what it added to stock and reopens the shopping list items it closed.
        Not for shopping list changes, product changes or an earlier undo.
        {Describe.ConfirmFirst}
        Before: take the operationId from the write that was wrong, or find it with pantry_get_product or purchases_get_history.
        Next: if the person wanted something different, record it the right way.
        """)]
    public async Task<string> Undo(
        [Description("From a write tool, pantry_get_product or purchases_get_history.")] Guid operationId,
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
        PtText.List("Lotes afetados:", result.AffectedLots.Select(PtText.Lot));
}

internal enum LotField { PackageContent, ExpiresOn, Location, Brand, PackageType }
