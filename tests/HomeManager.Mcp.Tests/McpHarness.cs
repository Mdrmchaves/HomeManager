using System.IO.Pipelines;
using System.Net;
using System.Text;
using System.Text.Json;
using HomeManager.Contracts.Pantry;
using HomeManager.Mcp.Api;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace HomeManager.Mcp.Tests;

/// <summary>
/// The real server and the SDK client connected by in-memory pipes, with <see cref="FakeApi"/> in place of the network.
/// Tests go from tool arguments as JSON to the HTTP request the API would receive.
/// </summary>
internal sealed class McpHarness : IAsyncDisposable
{
    private readonly ServiceProvider m_services;
    private readonly Task m_server;

    private McpHarness(ServiceProvider services, Task server, McpClient client)
    {
        m_services = services;
        m_server = server;
        Client = client;
    }

    public McpClient Client { get; }

    public static async Task<McpHarness> StartAsync(FakeApi api, RetryPolicy? retry = null)
    {
        var toServer = new Pipe();
        var toClient = new Pipe();

        var services = new ServiceCollection();
        services.AddLogging();
        services
            .AddPantryMcpServer(new McpSettings { ApiUrl = new Uri("https://api.test"), ApiKey = "hm_test" }, api)
            .WithStreamServerTransport(toServer.Reader.AsStream(), toClient.Writer.AsStream());
        services.AddSingleton(retry ?? new RetryPolicy { Delays = [TimeSpan.Zero, TimeSpan.Zero] });

        var provider = services.BuildServiceProvider();
        var running = provider.GetRequiredService<McpServer>().RunAsync();
        var client = await McpClient.CreateAsync(new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream()));
        return new McpHarness(provider, running, client);
    }

    /// <param name="arguments">Anonymous object with the tool arguments.</param>
    public async Task<(bool IsError, string Text)> CallAsync(string tool, object? arguments = null)
    {
        var json = JsonSerializer.SerializeToElement(arguments ?? new { }, JsonSerializerOptions.Web);
        var result = await Client.CallToolAsync(tool, json.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value));
        return (result.IsError == true, ((TextContentBlock)result.Content.Single()).Text);
    }

    public async ValueTask DisposeAsync()
    {
        await Client.DisposeAsync();
        await m_services.DisposeAsync();
        await m_server;
    }
}

/// <summary>Answers by "METHOD path" and records every request. An unknown route fails the test through a 404.</summary>
internal sealed class FakeApi : HttpMessageHandler
{
    private readonly Dictionary<string, Queue<Func<HttpResponseMessage>>> m_routes = [];

    public List<RecordedRequest> Requests { get; } = [];

    /// <summary>The only request that is not a name lookup.</summary>
    public RecordedRequest Request => Requests.Single(request => request.Path != "/api/pantry/lookups");

    public FakeApi Returns<T>(string route, T data) =>
        Answers(route, () => Json(HttpStatusCode.OK, Samples.Envelope(data)));

    public FakeApi Fails(string route, HttpStatusCode status, object? body = null) =>
        Answers(route, () => body is null ? new HttpResponseMessage(status) : Json(status, body));

    /// <summary>Answers are used in order; the last one repeats.</summary>
    public FakeApi Answers(string route, Func<HttpResponseMessage> answer)
    {
        var (method, path) = (route.Split(' ')[0], route.Split(' ')[1]);
        var key = $"{method} {PantryApi.BasePath}{path}";
        if (!m_routes.TryGetValue(key, out var answers))
            m_routes[key] = answers = new();
        answers.Enqueue(answer);
        return this;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var uri = request.RequestUri!;
        Requests.Add(new RecordedRequest(
            request.Method.Method,
            uri.AbsolutePath,
            Uri.UnescapeDataString(uri.Query),
            request.Content is null ? null : await request.Content.ReadAsStringAsync(ct),
            request.Headers.TryGetValues(PantryApi.IdempotencyKeyHeader, out var keys) ? keys.Single() : null));

        if (!m_routes.TryGetValue($"{request.Method} {uri.AbsolutePath}", out var answers))
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        return (answers.Count > 1 ? answers.Dequeue() : answers.Peek())();
    }

    private static HttpResponseMessage Json(HttpStatusCode status, object body) => new(status)
    {
        Content = new StringContent(JsonSerializer.Serialize(body, JsonSerializerOptions.Web), Encoding.UTF8, "application/json"),
    };
}

internal sealed record RecordedRequest(string Method, string Path, string Query, string? Body, string? IdempotencyKey);
