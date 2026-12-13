namespace HomeManager.Mcp;

/// <summary>Configuration read from the environment. A class, not a record, so ToString never prints the key.</summary>
internal sealed class McpSettings
{
    public const string UrlVariable = "HOMEMANAGER_API_URL";
    public const string KeyVariable = "HOMEMANAGER_API_KEY";

    public required Uri ApiUrl { get; init; }
    public required string ApiKey { get; init; }

    /// <exception cref="InvalidOperationException">A variable is missing or invalid. The message never contains the key.</exception>
    public static McpSettings Load(Func<string, string?> getVariable)
    {
        var url = Require(getVariable, UrlVariable, "the base address of the HomeManager API, e.g. https://homemanager.example.com");
        var key = Require(getVariable, KeyVariable, "a HomeManager API key, which starts with hm_");

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
            throw new InvalidOperationException($"{UrlVariable} is not a valid http(s) address.");
        if (uri.Scheme == "http" && !uri.IsLoopback)
            throw new InvalidOperationException($"{UrlVariable} must use https: the API key travels in a header. Plain http is accepted only for localhost.");
        // Checked here because HttpClient repeats an invalid header value in its exception message.
        if (key.Any(c => c is <= ' ' or > '~'))
            throw new InvalidOperationException($"{KeyVariable} contains spaces or invalid characters.");

        return new McpSettings { ApiUrl = uri, ApiKey = key };
    }

    private static string Require(Func<string, string?> getVariable, string name, string meaning)
    {
        var value = getVariable(name)?.Trim();
        return string.IsNullOrEmpty(value)
            ? throw new InvalidOperationException($"Environment variable {name} is missing. Set it to {meaning}.")
            : value;
    }
}
