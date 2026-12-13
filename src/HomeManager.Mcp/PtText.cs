using System.Globalization;
using System.Text.RegularExpressions;
using HomeManager.Contracts.Pantry;

namespace HomeManager.Mcp;

/// <summary>
/// Renders API data as short Portuguese text for the agent. Free text from the API goes through <see cref="Quote"/>.
/// </summary>
internal static partial class PtText
{
    private static readonly NumberFormatInfo s_numbers = new() { NumberDecimalSeparator = "," };

    /// <summary>One line between double quotes, so that stored text cannot pass for a line or a field of the result.</summary>
    public static string Quote(string text) => $"\"{Whitespace().Replace(text, " ").Trim().Replace('"', '\'')}\"";

    [GeneratedRegex(@"[\s\p{Cc}]+")]
    private static partial Regex Whitespace();

    /// <summary>Joins a header and its items as a bulleted list.</summary>
    public static string List(string header, IEnumerable<string> items) =>
        string.Join("\n", items.Select(item => $"- {item}").Prepend(header));

    public static string Number(decimal value) => value.ToString("0.###", s_numbers);

    public static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string Packages(decimal quantity) => $"{Number(quantity)} {(Math.Abs(quantity) == 1 ? "embalagem" : "embalagens")}";

    public static string Unit(ContentUnit unit) => unit.ToString().ToLowerInvariant();

    public static string Quantity(decimal quantity, QuantityUnit unit) =>
        unit == QuantityUnit.Package ? Packages(quantity) : $"{Number(quantity)} {unit.ToString().ToLowerInvariant()}";

    public static string Product(ProductSummary product)
    {
        var parts = new List<string> { $"{Quote(product.Name)} (productId {product.Id})" };

        var stock = Packages(product.TotalPackages);
        if (product.TotalContent > 0) stock += $", {Number(product.TotalContent)} {Unit(product.ContentUnit)}";
        if (product.HasUnknownContent) stock += " (há lotes sem conteúdo informado)";
        parts.Add($"estoque: {stock}");

        if (product.Level == StockLevel.Out) parts.Add("ACABOU");
        if (product.Level == StockLevel.Low) parts.Add("ABAIXO DO MÍNIMO");
        if (product is { MinQuantity: { } min, MinUnit: { } minUnit }) parts.Add($"mínimo: {Quantity(min, minUnit)}");
        if (product.ToMinimum is { } missing) parts.Add(ToMinimum(missing, product.ContentUnit));
        if (product.NextExpiresOn is { } expiresOn) parts.Add(Expiry(expiresOn, product.Expiry));
        parts.Add($"unidade: {Unit(product.ContentUnit)}");
        if (product.CategoryName is { } category) parts.Add($"categoria: {Quote(category)}");
        return string.Join(" | ", parts);
    }

    /// <param name="unit">Null for a shopping list item that is free text.</param>
    public static string ToMinimum(ToMinimum missing, ContentUnit? unit)
    {
        var suffix = unit is { } known ? $" {Unit(known)}" : "";
        var content = missing.MissingContent is { } amount ? $"{Number(amount)}{suffix}" : null;
        if (missing.Packages is not { } packages)
            return content is null ? "abaixo do mínimo" : $"{content} para o mínimo";

        var size = missing.PackageContent is { } packageContent ? $" de {Number(packageContent)}{suffix}" : "";
        return $"{Packages(packages)}{size} para o mínimo" + (content is null ? "" : $" (faltam {content})");
    }

    public static string Expiry(DateOnly expiresOn, ExpiryStatus status) => status switch
    {
        ExpiryStatus.Expired => $"VENCIDO em {Date(expiresOn)}",
        ExpiryStatus.ExpiringSoon => $"VENCE LOGO, em {Date(expiresOn)}",
        _ => $"validade: {Date(expiresOn)}",
    };

    public static string Lot(LotResponse lot)
    {
        var parts = new List<string> { $"lotId {lot.Id}", lot.Status == LotStatus.Depleted ? "esgotado" : $"resta: {Packages(lot.Quantity)}" };
        if (lot.PackageType is { } type) parts.Add($"tipo: {Quote(type)}");
        if (lot.PackageContent is { } content) parts.Add($"{Number(content)} {Unit(lot.ContentUnit)} por embalagem");
        if (lot.Brand is { } brand) parts.Add($"marca: {Quote(brand)}");
        parts.Add(lot.ExpiresOn is { } expiresOn ? Expiry(expiresOn, lot.Expiry) : "sem validade informada");
        if (lot.LocationName is { } location) parts.Add($"local: {Quote(location)}");
        parts.Add($"entrou em {Date(lot.EnteredOn)}");
        return string.Join(" | ", parts);
    }

    public static string Movement(MovementResponse movement)
    {
        var type = movement.Type switch
        {
            MovementType.Purchase => "compra",
            MovementType.Add => "entrada",
            MovementType.Consume => "consumo",
            MovementType.Discard => "descarte",
            MovementType.Adjust => "correção",
            MovementType.Revert => "desfazer",
            _ => movement.Type.ToString(),
        };
        // Same fixed UTC-3 the API uses for "today".
        var localTime = movement.CreatedAt.ToUniversalTime().AddHours(-3);
        var text = $"{localTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} | {type} " +
            $"{(movement.PackagesDelta > 0 ? "+" : "")}{Packages(movement.PackagesDelta)}";
        if (movement.ActorName is { } actor) text += $" | por {Quote(actor)}";
        if (movement.Reason is { } reason) text += $" | motivo: {Quote(reason)}";
        if (movement.Reverted) text += " | já desfeita";
        return $"{text} | operationId {movement.OperationId}";
    }

    public static string ShoppingItem(ShoppingItemResponse item)
    {
        var parts = new List<string> { $"{Quote(item.Name)} (itemId {item.Id}{(item.ProductId is { } productId ? $", productId {productId}" : "")})" };
        if (item is { RequestedQuantity: { } quantity, RequestedUnit: { } unit }) parts.Add($"pedido: {Quantity(quantity, unit)}");
        if (item.ToMinimum is { } missing) parts.Add(ToMinimum(missing, item.ContentUnit));
        if (item.Note is { } note) parts.Add($"nota: {Quote(note)}");
        return string.Join(" | ", parts);
    }

    public static string Purchase(PurchaseDetail purchase)
    {
        var summary = purchase.Summary;
        var header = $"Compra de {Date(summary.PurchasedOn)}";
        if (summary.StoreName is { } store) header += $" em {Quote(store)}";
        if (summary.TotalAmount is { } total) header += $" | total: {Money(total, summary.Currency)}";
        if (summary.Voided) header += " | ANULADA";
        return List($"{header} | operationId {summary.OperationId}", purchase.Lines.Select(line => PurchaseLine(line, summary.Currency)));
    }

    private static string PurchaseLine(PurchaseLineResponse line, string currency)
    {
        var parts = new List<string> { Quote(line.Name), Packages(line.Quantity) };
        if (line.PackageType is { } type) parts.Add($"tipo: {Quote(type)}");
        if (line is { PackageContent: { } content, ContentUnit: { } unit }) parts.Add($"{Number(content)} {Unit(unit)} por embalagem");
        if (line.Brand is { } brand) parts.Add($"marca: {Quote(brand)}");
        if (line.UnitPrice is { } unitPrice) parts.Add($"{Money(unitPrice, currency)} cada");
        if (line.TotalPrice is { } totalPrice) parts.Add($"total: {Money(totalPrice, currency)}");
        if (line.Description is { } description) parts.Add($"na nota: {Quote(description)}");
        if (line.ProductId is { } productId) parts.Add($"productId {productId}");
        parts.Add(line.LotId is { } lotId ? $"lotId {lotId}" : "só no histórico, sem estoque");
        return string.Join(" | ", parts);
    }

    /// <summary>What to ask about a bought item, or null. The storage place is left out: it is recorded when said, never asked for.</summary>
    public static string? MissingDetails(PurchaseLineResponse line)
    {
        var details = line.MissingFields.Where(field => field != "locationId").Select(field => field switch
        {
            "expiresOn" => "validade",
            "packageContent" => "conteúdo da embalagem",
            _ => field,
        }).ToList();
        return details.Count == 0 ? null : $"{Quote(line.Name)}: {string.Join(", ", details)}";
    }

    private static string Money(decimal amount, string currency) => $"{currency} {amount.ToString("0.00", s_numbers)}";
}
