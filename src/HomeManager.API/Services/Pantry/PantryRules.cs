using System.Globalization;
using System.Text;
using HomeManager.Contracts.Pantry;

namespace HomeManager.API.Services.Pantry;

/// <summary>Pure rules: input validation, unit conversion, rounding, expiry and minimum.</summary>
internal static class PantryRules
{
    public const int DefaultExpiringDays = 7;

    private const decimal MaxQuantity = 1_000_000m;
    private const decimal MaxAmount = 1_000_000_000m;

    // ── Text ──────────────────────────────────────────────────────────

    public static string RequiredText(string? value, string field, int maxLength) =>
        OptionalText(value, field, maxLength) ?? throw PantryException.Validation($"{field} is required");

    /// <summary>Trims; blank becomes null.</summary>
    public static string? OptionalText(string? value, string field, int maxLength)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
            return null;
        if (text.Length > maxLength)
            throw PantryException.Validation($"{field} cannot exceed {maxLength} characters");
        if (text.Contains('\0'))
            throw PantryException.Validation($"{field} has invalid characters");
        return text;
    }

    public static string NormalizeName(string name) => name.Trim().ToLowerInvariant();

    /// <summary>Lowercase without accents, because receipts are printed without them.</summary>
    public static string Fold(string text)
    {
        var letters = text.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark);
        return string.Concat(letters).ToLowerInvariant();
    }

    // ── Numbers ───────────────────────────────────────────────────────

    public static decimal Quantity(decimal value, string field, bool allowZero = false)
    {
        if (value < 0 || (value == 0 && !allowZero))
            throw PantryException.Validation($"{field} must be greater than zero");
        if (value > MaxQuantity)
            throw PantryException.Validation($"{field} cannot exceed {MaxQuantity}");
        if (decimal.Round(value, 3) != value)
            throw PantryException.Validation($"{field} accepts at most 3 decimal places");
        return value;
    }

    public static decimal? Amount(decimal? value, string field, int decimals)
    {
        if (value is < 0 or > MaxAmount)
            throw PantryException.Validation($"{field} must be between 0 and {MaxAmount}");
        if (value is not null && decimal.Round(value.Value, decimals) != value)
            throw PantryException.Validation($"{field} accepts at most {decimals} decimal places");
        return value;
    }

    /// <summary>Rounds to the 3 decimals shown to clients and drops trailing zeros.</summary>
    public static decimal Shown(decimal value) =>
        Math.Round(value, 3, MidpointRounding.AwayFromZero) / 1.0000000000000000000000000000m;

    /// <summary>True when the value is too small to show, such as what is left after removing the quantity shown.</summary>
    public static bool IsNegligible(decimal value) => value <= 0.0005m;

    // ── Units ─────────────────────────────────────────────────────────

    public static QuantityUnit AsQuantityUnit(this ContentUnit unit) => unit switch
    {
        ContentUnit.G => QuantityUnit.G,
        ContentUnit.Ml => QuantityUnit.Ml,
        _ => QuantityUnit.Un,
    };

    public static string Name(QuantityUnit unit) => unit.ToString().ToLowerInvariant();

    /// <summary>Converts a content quantity to the product's unit.</summary>
    public static decimal ToContent(decimal value, QuantityUnit unit, ContentUnit productUnit) =>
        (unit, productUnit) switch
        {
            (QuantityUnit.G, ContentUnit.G) or (QuantityUnit.Ml, ContentUnit.Ml) or (QuantityUnit.Un, ContentUnit.Un) => value,
            (QuantityUnit.Kg, ContentUnit.G) or (QuantityUnit.L, ContentUnit.Ml) => value * 1000,
            _ => throw PantryException.IncompatibleUnit(
                $"Unit '{Name(unit)}' does not apply to a product measured in '{Name(productUnit.AsQuantityUnit())}'"),
        };

    /// <summary>
    /// Validates a quantity and unit that go together and expresses them in packages or in the product's unit.
    /// Without a product (free text on the shopping list) the unit is kept as it came.
    /// </summary>
    public static (decimal? Quantity, QuantityUnit? Unit) QuantityPair(
        decimal? quantity, QuantityUnit? unit, ContentUnit? productUnit, string quantityField, string unitField)
    {
        if (quantity is null != unit is null)
            throw PantryException.Validation($"{quantityField} and {unitField} go together");
        if (quantity is null || unit is null)
            return (null, null);

        Quantity(quantity.Value, quantityField);
        return unit == QuantityUnit.Package || productUnit is null
            ? (quantity, unit)
            : (ToContent(quantity.Value, unit.Value, productUnit.Value), productUnit.Value.AsQuantityUnit());
    }

    /// <summary>Content of one package in the product's unit; null when unknown.</summary>
    public static decimal? PackageContent(PackageDetails package, ContentUnit productUnit)
    {
        if (package.PackageContentUnit == QuantityUnit.Package)
            throw PantryException.Validation("packageContentUnit cannot be 'package'");
        if (package.PackageContent is not { } content)
            return productUnit == ContentUnit.Un ? 1 : null;
        return ToContent(
            Quantity(content, "packageContent"), package.PackageContentUnit ?? productUnit.AsQuantityUnit(), productUnit);
    }

    // ── Expiry and minimum ────────────────────────────────────────────

    public static ExpiryStatus Expiry(DateOnly? expiresOn, DateOnly today, int expiringDays = DefaultExpiringDays) =>
        expiresOn switch
        {
            null => ExpiryStatus.None,
            { } date when date < today => ExpiryStatus.Expired,
            { } date when date <= today.AddDays(expiringDays) => ExpiryStatus.ExpiringSoon,
            _ => ExpiryStatus.Ok,
        };

    /// <param name="packages">Packages left.</param>
    /// <param name="content">Known content left.</param>
    /// <param name="lastPackageContent">Size of the last package that entered stock, when known.</param>
    public static ToMinimum? MissingToMinimum(
        decimal? minQuantity, QuantityUnit? minUnit, decimal packages, decimal content, decimal? lastPackageContent)
    {
        if (minQuantity is null)
            return null;

        var missing = minQuantity.Value - (minUnit == QuantityUnit.Package ? packages : content);
        if (missing <= 0)
            return null;
        if (minUnit == QuantityUnit.Package)
            return new ToMinimum((int)Math.Ceiling(missing), null, null);

        int? toBuy = lastPackageContent is null
            ? null
            : (int)Math.Min(int.MaxValue, Math.Ceiling(missing / lastPackageContent.Value));
        return new ToMinimum(toBuy, lastPackageContent, Shown(missing));
    }
}
