using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;

namespace HomeManager.API.Tests.Infrastructure;

/// <summary>
/// Fake Frankfurter. Primary handler of the "frankfurter" named client, so tests never reach the internet.
/// Rates are expressed as "1 <c>from</c> = <c>rate</c> <c>to</c>".
/// Supported requests (the only ones FinanceService makes):
/// <list type="bullet">
/// <item><c>/v1/{yyyy-MM-dd}?base=X&amp;symbols=Y</c>: historical; looks up the dated rate, then the undated one.</item>
/// <item><c>/v1/latest?base=B&amp;symbols=S1,S2</c>: for each S, returns 1 B = (1 / rate(S to B)) S, or rate(B to S) if only that is configured.</item>
/// </list>
/// Unconfigured requests return 404 and are still recorded in <see cref="Calls"/>.
/// With <see cref="Fail"/> = true every request returns 500.
/// </summary>
public sealed class FakeRatesHandler : HttpMessageHandler
{
    private readonly object m_lock = new();
    private readonly Dictionary<(string From, string To, DateOnly? Date), decimal> m_rates = new();
    private readonly ConcurrentQueue<string> m_calls = new();

    /// <summary>When true, every request returns HTTP 500.</summary>
    public bool Fail { get; set; }

    /// <summary>Path + query of every request received (e.g. "/v1/latest?base=BRL&amp;symbols=EUR,USD,PYG"), in order.</summary>
    public IReadOnlyList<string> Calls => m_calls.ToArray();

    /// <summary>Configures "1 from = rate to". With <paramref name="date"/> null it applies to any date (and to latest).</summary>
    public void SetRate(string from, string to, decimal rate, DateOnly? date = null)
    {
        lock (m_lock) m_rates[(from.ToUpperInvariant(), to.ToUpperInvariant(), date)] = rate;
    }

    /// <summary>Back to the default state: no rates, no failure, no recorded calls.</summary>
    public void Reset()
    {
        lock (m_lock) m_rates.Clear();
        Fail = false;
        m_calls.Clear();
    }

    // The factory may recycle handlers (default 2 min); this instance is shared for the whole run, so never dispose it.
    protected override void Dispose(bool disposing) { }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        m_calls.Enqueue(uri.PathAndQuery);

        if (Fail) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));

        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        var baseCur = (query["base"] ?? "").ToUpperInvariant();
        var symbols = (query["symbols"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => s.ToUpperInvariant()).ToArray();
        var last = uri.AbsolutePath.TrimEnd('/').Split('/').Last();

        var result = new Dictionary<string, decimal>();
        lock (m_lock)
        {
            if (last == "latest")
            {
                foreach (var s in symbols)
                {
                    if (Lookup(s, baseCur, null) is { } inv && inv != 0) result[s] = 1m / inv;
                    else if (Lookup(baseCur, s, null) is { } direct) result[s] = direct;
                }
            }
            else if (DateOnly.TryParseExact(last, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            {
                foreach (var s in symbols)
                    if (Lookup(baseCur, s, date) is { } r) result[s] = r;
            }
        }

        if (result.Count == 0) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

        var body = "{\"base\":\"" + baseCur + "\",\"rates\":{" + string.Join(",",
            result.Select(kv => $"\"{kv.Key}\":{kv.Value.ToString(CultureInfo.InvariantCulture)}")) + "}}";
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        });
    }

    private decimal? Lookup(string from, string to, DateOnly? date)
    {
        if (date is not null && m_rates.TryGetValue((from, to, date), out var dated)) return dated;
        return m_rates.TryGetValue((from, to, null), out var any) ? any : null;
    }
}
