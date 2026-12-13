using System.Text.Json.Serialization.Metadata;
using HomeManager.Contracts.Pantry;

namespace HomeManager.API.Extensions;

public static class ContractJson
{
    /// <summary>
    /// Makes the parameters without a default value of the contract records mandatory, so a missing unit is a 400
    /// instead of silently becoming the first enum value. Types of the other modules are not affected.
    /// </summary>
    public static void RequireContractFields(JsonTypeInfo type)
    {
        if (type.Type.Assembly != typeof(PantryApi).Assembly)
            return;
        foreach (var property in type.Properties)
            if (property.AssociatedParameter is { HasDefaultValue: false })
                property.IsRequired = true;
    }
}
