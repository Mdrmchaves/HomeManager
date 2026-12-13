namespace HomeManager.Mcp.Tools;

/// <summary>
/// Descriptions shared by tools that take the same parameter. The agent carries all of them in its context,
/// so what the schema already says (type, format, allowed values) is not repeated here.
/// </summary>
internal static class Describe
{
    public const string ConfirmFirst = "WRITES: tell the person exactly what will be recorded, and call only after they confirm.";

    public const string ProductId = "From pantry_find_products.";

    public const string Force =
        "True only to repeat a call refused with possible_duplicate or expired_on_entry, after the person confirmed it.";

    public const string Reason = "Short, in Portuguese, if the person gave one.";

    public const string RemovedQuantity = "In the given unit. 0.5 package is half a package.";
    public const string RemovedUnit = "package counts packages; the others measure content and must fit the product's unit.";

    public const string NewProductName =
        "Instead of productId, only when pantry_find_products found no match: generic name to create, without brand or size, e.g. \"Maionese\".";
    public const string NewProductUnit =
        "Required with newProductName and fixed forever: g for weight, ml for liquids, un for things counted (eggs, sponges).";
    public const string NewProductCategory = "Category name for the new product. Only if the person said it; never guess one.";

    public const string PackageQuantity = "Number of packages: 2 for \"2 sachês de 800 g\".";
    public const string PackageType = "In Portuguese, e.g. \"sachê\", \"pote\".";
    public const string PackageContent = "Size of each package: 800 for \"2 sachês de 800 g\". Omit if unknown.";
    public const string PackageContentUnit = "Unit of packageContent; package is not valid here. Default: the product's unit.";
    public const string Brand = "E.g. \"Hellmann's\".";
    public const string Barcode = "Digits only.";
    public const string ExpiresOn = "Omit if the person did not say it; never guess.";
    public const string Location = "Storage place name. Only if the person said it; never guess one. Default: the product's usual place.";
}
