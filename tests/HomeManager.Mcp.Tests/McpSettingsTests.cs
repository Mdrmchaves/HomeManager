namespace HomeManager.Mcp.Tests;

public class McpSettingsTests
{
    [Theory]
    [InlineData("https://api.example.com")]
    [InlineData("http://localhost:8080")]
    [InlineData("http://127.0.0.1:8080/")]
    public void Accepts_https_and_local_http(string url) => Assert.Equal(new Uri(url), Load(url, "hm_key").ApiUrl);

    [Theory]
    [InlineData(null, "hm_key", "HOMEMANAGER_API_URL is missing")]
    [InlineData("https://api.example.com", " ", "HOMEMANAGER_API_KEY is missing")]
    [InlineData("api.example.com", "hm_key", "not a valid")]
    [InlineData("http://api.example.com", "hm_key", "must use https")]
    [InlineData("https://api.example.com", "hm_se\ncret", "invalid characters")]
    public void Rejects_bad_configuration_without_printing_the_key(string? url, string key, string expected)
    {
        var message = Assert.Throws<InvalidOperationException>(() => Load(url, key)).Message;

        Assert.Contains(expected, message);
        Assert.DoesNotContain("hm_se", message);
    }

    private static McpSettings Load(string? url, string key) =>
        McpSettings.Load(name => name == McpSettings.UrlVariable ? url : key);
}
