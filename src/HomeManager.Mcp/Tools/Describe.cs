namespace HomeManager.Mcp.Tools;

/// <summary>Descriptions shared by tools that take the same parameter. The agent reads these texts.</summary>
internal static class Describe
{
    public const string ConfirmFirst =
        "WRITES DATA: first tell the person exactly what will be recorded, and call it only after they confirm.";

    public const string ProductId = "productId returned by pantry_find_products.";

    public const string Force =
        "Leave false. Set true only to repeat a call that was refused with possible_duplicate or expired_on_entry, after the person confirmed it is intended.";

    public const string Reason = "Short reason in Portuguese, if the person gave one.";

    public const string NewProductName =
        "Only when pantry_find_products found no match: name of the product to create, generic and without brand or size, e.g. \"Maionese\". Use it instead of productId.";
    public const string NewProductUnit =
        "Required with newProductName: how the product is measured. g for weight, ml for liquids, un for things counted in units (eggs, sponges). It cannot be changed later.";
    public const string NewProductCategory =
        "Category name for the new product, e.g. \"Laticínios\". An unknown name returns the valid ones.";

    public const string PackageQuantity = "Number of packages, not their content: 2 for \"2 sachês de 800 g\".";
    public const string PackageType = "Kind of package in Portuguese, e.g. \"sachê\", \"pote\", \"caixa\".";
    public const string PackageContent = "How much each package holds: 800 for \"2 sachês de 800 g\". Omit if unknown.";
    public const string PackageContentUnit = "Unit of packageContent: g, kg, ml, l or un. Never package. When omitted, the product's own unit.";
    public const string Brand = "Brand, e.g. \"Hellmann's\".";
    public const string Barcode = "Barcode digits, if known.";
    public const string ExpiresOn = "Expiry date, YYYY-MM-DD. Omit if the person did not say it; never guess.";
    public const string Location = "Storage place name, e.g. \"Geladeira\". An unknown name returns the valid ones. When omitted, the product's default place.";
}
