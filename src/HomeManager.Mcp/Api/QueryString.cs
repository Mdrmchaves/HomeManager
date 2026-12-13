using System.Globalization;

namespace HomeManager.Mcp.Api;

/// <summary>Builds a query string, leaving out the parameters that have no value.</summary>
internal sealed class QueryString
{
    private readonly List<string> m_pairs = [];

    public QueryString Add(string name, object? value)
    {
        var text = value is DateOnly date ? PtText.Date(date) : Convert.ToString(value, CultureInfo.InvariantCulture);
        if (!string.IsNullOrEmpty(text))
            m_pairs.Add($"{name}={Uri.EscapeDataString(text)}");
        return this;
    }

    public override string ToString() => m_pairs.Count == 0 ? "" : "?" + string.Join('&', m_pairs);
}
