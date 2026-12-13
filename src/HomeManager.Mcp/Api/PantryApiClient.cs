using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using HomeManager.Contracts.Pantry;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;

namespace HomeManager.Mcp.Api;

/// <summary>
/// Sends requests to <c>/api/pantry</c>. Every failure becomes an <see cref="McpException"/> whose message
/// reaches the agent and says what to do next.
/// </summary>
internal sealed class PantryApiClient(HttpClient http, RetryPolicy retry, ILogger<PantryApiClient> logger)
{
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web)
    {
        // Does not affect the PATCH records: an Optional field that is set to null is still written.
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public Task<T> GetAsync<T>(string path, CancellationToken ct) =>
        SendAsync<T>(HttpMethod.Get, path, null, isWrite: false, ct);

    /// <summary>POST that only reads, so it carries no idempotency key.</summary>
    public Task<T> QueryAsync<T>(string path, object body, CancellationToken ct) =>
        SendAsync<T>(HttpMethod.Post, path, body, isWrite: false, ct);

    public Task<T> WriteAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct) =>
        SendAsync<T>(method, path, body, isWrite: true, ct);

    public async Task DeleteAsync(string path, CancellationToken ct)
    {
        using var response = await SendWithRetriesAsync(HttpMethod.Delete, path, null, isWrite: true, ct);
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, bool isWrite, CancellationToken ct)
    {
        using var response = await SendWithRetriesAsync(method, path, body, isWrite, ct);
        try
        {
            var json = await response.Content.ReadAsByteArrayAsync(ct);
            if (JsonSerializer.Deserialize<PantryResponse<T>>(json, s_json) is { Data: { } data })
                return data;
        }
        catch (JsonException ex)
        {
            logger.LogError(ex, "Unexpected body in a {Status} response", (int)response.StatusCode);
        }
        throw ApiErrors.UnexpectedBody(isWrite);
    }

    /// <summary>
    /// Returns a successful response or throws. The idempotency key is created once, so a retry of a write
    /// that did reach the API gets the original answer instead of repeating it.
    /// </summary>
    private async Task<HttpResponseMessage> SendWithRetriesAsync(
        HttpMethod method, string path, object? body, bool isWrite, CancellationToken ct)
    {
        var json = body is null ? null : JsonSerializer.SerializeToUtf8Bytes(body, body.GetType(), s_json);
        var idempotencyKey = isWrite ? Guid.NewGuid().ToString() : null;

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(retry.Timeout);
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                using var request = new HttpRequestMessage(method, path);
                if (json is not null)
                    request.Content = new ByteArrayContent(json) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } };
                if (idempotencyKey is not null)
                    request.Headers.Add(PantryApi.IdempotencyKeyHeader, idempotencyKey);

                string failure;
                try
                {
                    var response = await http.SendAsync(request, limit.Token);
                    if (response.IsSuccessStatusCode)
                        return response;

                    using (response)
                    {
                        if (!IsTransient(response.StatusCode))
                            throw await ApiErrors.FromResponseAsync(response, isWrite, limit.Token);
                        failure = $"HTTP {(int)response.StatusCode}";
                    }
                }
                catch (HttpRequestException ex)
                {
                    failure = ex.HttpRequestError.ToString();
                }

                if (attempt == retry.Delays.Count)
                    throw ApiErrors.Unreachable(isWrite);

                logger.LogWarning("Pantry API unavailable ({Failure}), retry {Retry} of {Total}", failure, attempt + 1, retry.Delays.Count);
                await Task.Delay(retry.Delays[attempt], limit.Token);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw ApiErrors.TimedOut(isWrite);
        }
    }

    private static bool IsTransient(HttpStatusCode status) =>
        status is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;
}
