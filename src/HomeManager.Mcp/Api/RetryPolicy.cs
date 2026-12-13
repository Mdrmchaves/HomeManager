namespace HomeManager.Mcp.Api;

/// <summary>The API host sleeps when idle and can take about a minute to wake up.</summary>
internal sealed record RetryPolicy
{
    /// <summary>Limit for one API call, retries and waits included.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>Wait before each retry; the length is the number of retries.</summary>
    public IReadOnlyList<TimeSpan> Delays { get; init; } =
        [TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(25)];
}
