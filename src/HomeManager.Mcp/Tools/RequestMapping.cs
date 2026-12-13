using HomeManager.Contracts;
using HomeManager.Contracts.Pantry;
using HomeManager.Mcp.Api;
using ModelContextProtocol;

namespace HomeManager.Mcp.Tools;

/// <summary>Mapping from flat tool parameters to contract records that more than one tool needs.</summary>
internal static class RequestMapping
{
    /// <summary>Null when no new product was asked for.</summary>
    public static async Task<CreateProductRequest?> NewProductAsync(
        Lookups lookups, string? name, ContentUnit? unit, string? category)
    {
        if (name is null)
        {
            return unit is null && category is null
                ? null
                : throw new McpException("newProductUnit e newProductCategory só valem junto com newProductName. Nada foi gravado. Informe newProductName, ou retire os dois e use productId.");
        }
        if (unit is null)
            throw new McpException($"Falta newProductUnit (g, ml ou un) para criar {PtText.Quote(name)}. Nada foi gravado. Na dúvida, pergunte à pessoa como o produto é medido.");

        return new CreateProductRequest(name, unit.Value, CategoryId: await lookups.CategoryIdOrIgnoreAsync(category));
    }

    /// <summary>
    /// PATCH field: absent when there is nothing to change, null when its name is in <paramref name="clear"/>.
    /// A null argument never clears, because many clients fill unused parameters with null.
    /// </summary>
    public static Optional<T> Patch<T, TField>(T? value, TField field, TField[]? clear) where TField : struct, Enum
    {
        if (clear?.Contains(field) != true)
            return value is null ? default : new Optional<T>(true, value);

        return value is null
            ? new Optional<T>(true, default)
            : throw new McpException($"O campo {field} veio com valor novo e também em clear. Nada foi gravado. Escolha um dos dois.");
    }
}
