using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using HomeManager.Contracts.Pantry;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace HomeManager.Mcp.Tests;

/// <summary>Launches the real executable and talks to it over stdio, with a local HTTP server in place of the API.</summary>
public class StdioEndToEndTests
{
    private const string ApiKey = "hm_secret-key-for-tests";
    private static readonly string s_server = typeof(McpSettings).Assembly.Location;

    [Fact]
    public async Task Lists_and_calls_tools_without_leaking_the_key()
    {
        using var fakeApi = StartListener(out var url);
        var receivedKey = AnswerOneSearchAsync(fakeApi);

        var stderr = new List<string>();
        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Command = "dotnet",
            Arguments = [s_server],
            EnvironmentVariables = new Dictionary<string, string?>
            {
                [McpSettings.UrlVariable] = url,
                [McpSettings.KeyVariable] = ApiKey,
            },
            StandardErrorLines = line => { lock (stderr) stderr.Add(line); },
        });

        await using (var client = await McpClient.CreateAsync(transport))
        {
            Assert.Contains("pantry_find_products", (await client.ListToolsAsync()).Select(tool => tool.Name));

            var result = await client.CallToolAsync("pantry_find_products", new Dictionary<string, object?> { ["queries"] = new[] { "leite" } });

            Assert.NotEqual(true, result.IsError);
            var text = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
            Assert.Contains("\"Leite\"", text);
            Assert.Contains(Samples.Milk.Id.ToString(), text);
            Assert.DoesNotContain(ApiKey, text);
        }

        Assert.Equal(ApiKey, await receivedKey);
        lock (stderr) Assert.DoesNotContain(stderr, line => line.Contains(ApiKey));
    }

    [Fact]
    public async Task Missing_configuration_exits_with_a_clear_message_on_stderr()
    {
        var start = new ProcessStartInfo("dotnet", [s_server])
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.Environment.Remove(McpSettings.UrlVariable);
        start.Environment.Remove(McpSettings.KeyVariable);

        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(1, process.ExitCode);
        Assert.Contains(McpSettings.UrlVariable, await stderr);
        Assert.Empty(await stdout);
    }

    private static HttpListener StartListener(out string url)
    {
        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            url = $"http://localhost:{((IPEndPoint)probe.LocalEndpoint).Port}/";
        }
        var listener = new HttpListener { Prefixes = { url } };
        listener.Start();
        return listener;
    }

    /// <summary>Returns the key the request came with.</summary>
    private static async Task<string?> AnswerOneSearchAsync(HttpListener listener)
    {
        var context = await listener.GetContextAsync();
        var key = context.Request.Headers[PantryApi.ApiKeyHeader];
        var found = context.Request.Url!.AbsolutePath == "/api/pantry/products/search";
        context.Response.StatusCode = found ? 200 : 404;
        if (found)
        {
            IReadOnlyList<ProductSearchResult> results = [new("leite", [new ProductMatchResult(Samples.Milk, ProductMatch.Name)])];
            await JsonSerializer.SerializeAsync(context.Response.OutputStream, Samples.Envelope(results), JsonSerializerOptions.Web);
        }
        context.Response.Close();
        return key;
    }
}
