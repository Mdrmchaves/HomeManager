using HomeManager.Contracts.Pantry;
using ModelContextProtocol;

namespace HomeManager.Mcp.Api;

/// <summary>
/// Turns category and location names into ids. Created per tool call: it fetches the names at most once,
/// and only when a name was given.
/// </summary>
internal sealed class Lookups(PantryApiClient api, CancellationToken ct)
{
    private Task<PantryLookups>? m_lookups;

    public async Task<Guid?> CategoryIdAsync(string? name) =>
        name is null ? null : Resolve(name, "Categoria", (await LoadAsync()).Categories);

    public async Task<Guid?> LocationIdAsync(string? name) =>
        name is null ? null : Resolve(name, "Local", (await LoadAsync()).Locations);

    private Task<PantryLookups> LoadAsync() => m_lookups ??= api.GetAsync<PantryLookups>("lookups", ct);

    private static Guid Resolve(string name, string kind, IReadOnlyList<LookupItem> items)
    {
        var match = items.FirstOrDefault(item => string.Equals(item.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase));
        if (match is not null)
            return match.Id;

        var valid = items.Count == 0 ? "nenhum cadastrado" : string.Join(", ", items.Select(item => PtText.Quote(item.Name)));
        throw new McpException(
            $"{kind} {PtText.Quote(name)} não existe. Nada foi gravado. Opções válidas: {valid}.\n" +
            "O que fazer: use um desses nomes exatamente como está, ou omita o campo. Na dúvida, pergunte à pessoa.");
    }
}
