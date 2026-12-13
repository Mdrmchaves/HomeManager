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

    /// <param name="unit">Null when the response does not say which unit the product uses.</param>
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
}
