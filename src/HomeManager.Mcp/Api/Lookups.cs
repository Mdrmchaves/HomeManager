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
    private readonly SortedSet<string> m_ignored = [];

    public async Task<Guid?> CategoryIdAsync(string? name) =>
        name is null ? null : Resolve(name, "Categoria", (await LoadAsync()).Categories);

    public async Task<Guid?> LocationIdAsync(string? name) =>
        name is null ? null : Resolve(name, "Local", (await LoadAsync()).Locations);

    /// <summary>
    /// For new stock, where the category is only a detail: an unknown name is left out and reported by <see cref="IgnoredNote"/>,
    /// instead of refusing a whole purchase.
    /// </summary>
    public async Task<Guid?> CategoryIdOrIgnoreAsync(string? name) =>
        name is null ? null : FindOrIgnore(name, "Categoria", (await LoadAsync()).Categories);

    /// <inheritdoc cref="CategoryIdOrIgnoreAsync"/>
    public async Task<Guid?> LocationIdOrIgnoreAsync(string? name) =>
        name is null ? null : FindOrIgnore(name, "Local", (await LoadAsync()).Locations);

    /// <summary>Text to append to the result of the write; empty when every name was found.</summary>
    public string IgnoredNote() => m_ignored.Count == 0
        ? string.Empty
        : $"\n\n{PtText.List("Gravado sem estes detalhes, que não existem no HomeManager. Não registre de novo; avise a pessoa:", m_ignored)}";

    private Task<PantryLookups> LoadAsync() => m_lookups ??= api.GetAsync<PantryLookups>("lookups", ct);

    private Guid? FindOrIgnore(string name, string kind, IReadOnlyList<LookupItem> items)
    {
        var id = Find(name, items);
        if (id is null)
            m_ignored.Add($"{kind} {PtText.Quote(name)}. Opções válidas: {ValidNames(items)}");
        return id;
    }

    private static Guid Resolve(string name, string kind, IReadOnlyList<LookupItem> items) =>
        Find(name, items) ?? throw new McpException(
            $"{kind} {PtText.Quote(name)} não existe. Nada foi gravado. Opções válidas: {ValidNames(items)}.\n" +
            "O que fazer: use um desses nomes exatamente como está, ou omita o campo. Na dúvida, pergunte à pessoa.");

    private static Guid? Find(string name, IReadOnlyList<LookupItem> items) =>
        items.FirstOrDefault(item => string.Equals(item.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase))?.Id;

    private static string ValidNames(IReadOnlyList<LookupItem> items) =>
        items.Count == 0 ? "nada cadastrado" : string.Join(", ", items.Select(item => PtText.Quote(item.Name)));
}
