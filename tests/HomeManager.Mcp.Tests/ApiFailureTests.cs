using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using HomeManager.Contracts.Pantry;
using HomeManager.Mcp.Api;
using static HomeManager.Mcp.Tests.Samples;

namespace HomeManager.Mcp.Tests;

public class ApiFailureTests
{
    private const string Consume = "POST /stock/consume";
    private static readonly object s_consumeArguments = new { quantity = 1, unit = "package", productId = ProductId };

    [Theory]
    [InlineData(PantryErrorCodes.PossibleDuplicate, "force = true")]
    [InlineData(PantryErrorCodes.ExpiredOnEntry, "force = true")]
    [InlineData(PantryErrorCodes.InsufficientStock, "pantry_correct_lot")]
    [InlineData(PantryErrorCodes.UnknownPackageContent, "unit = package")]
    [InlineData(PantryErrorCodes.ProductExists, "restaurá-lo")]
    [InlineData("a_code_from_a_newer_api", "explique o motivo")]
    public async Task Pantry_errors_say_what_to_do_and_are_not_retried(string code, string advice)
    {
        var existingId = Guid.NewGuid();
        var api = new FakeApi().Fails(Consume, HttpStatusCode.Conflict, new PantryError(false, code, "Motivo da API", existingId, DateTime.UnixEpoch));

        var (isError, text) = await ConsumeAsync(api);

        Assert.True(isError);
        Assert.StartsWith("A API recusou o pedido e nada foi gravado. Motivo: \"Motivo da API\".", text);
        Assert.Contains(existingId.ToString(), text);
        Assert.Contains($"Código: {code}", text);
        Assert.Contains(advice, text);
        Assert.Contains("\"force\":false", api.Request.Body);
    }

    [Fact]
    public async Task Every_contract_code_has_its_own_advice()
    {
        var codes = typeof(PantryErrorCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(field => (string)field.GetValue(null)!)
            .Where(code => code != PantryErrorCodes.IdempotencyKeyReused); // each call creates its own key

        foreach (var code in codes)
        {
            var api = new FakeApi().Fails(Consume, HttpStatusCode.Conflict, new PantryError(false, code, "x", null, DateTime.UnixEpoch));
            Assert.DoesNotContain("explique o motivo", (await ConsumeAsync(api)).Text);
        }
    }

    [Fact]
    public async Task Validation_problem_details_lists_the_fields()
    {
        var api = new FakeApi().Fails(Consume, HttpStatusCode.BadRequest, new
        {
            title = "One or more validation errors occurred.",
            status = 400,
            errors = new Dictionary<string, string[]> { ["Quantity"] = ["Deve ser maior que zero."] },
        });

        var (isError, text) = await ConsumeAsync(api);

        Assert.True(isError);
        Assert.Contains("Quantity: Deve ser maior que zero.", text);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "criar outra chave")]
    [InlineData(HttpStatusCode.Forbidden, "pantry:write")]
    [InlineData(HttpStatusCode.NotFound, "HOMEMANAGER_API_URL")]
    [InlineData(HttpStatusCode.InternalServerError, "pode ou não ter sido gravada")]
    public async Task Empty_error_bodies_get_a_clear_message(HttpStatusCode status, string expected)
    {
        var api = new FakeApi().Fails(Consume, status);

        var (isError, text) = await ConsumeAsync(api);

        Assert.True(isError);
        Assert.Contains(expected, text);
        Assert.Single(api.Requests);
    }

    [Fact]
    public async Task Rate_limit_says_how_long_to_wait()
    {
        var api = new FakeApi().Answers(Consume, () => new HttpResponseMessage(HttpStatusCode.TooManyRequests)
        {
            Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(17)) },
        });

        var (isError, text) = await ConsumeAsync(api);

        Assert.True(isError);
        Assert.Contains("17 segundos", text);
        Assert.Single(api.Requests);
    }

    [Fact]
    public async Task Retries_reuse_the_idempotency_key_and_each_call_gets_a_new_one()
    {
        var api = new FakeApi()
            .Answers(Consume, () => throw new HttpRequestException("connection refused"))
            .Fails(Consume, HttpStatusCode.ServiceUnavailable)
            .Returns(Consume, new StockOperationResponse(OperationId, Milk, [MilkLot]));
        await using var mcp = await McpHarness.StartAsync(api);

        var first = await mcp.CallAsync("pantry_consume", s_consumeArguments);
        await mcp.CallAsync("pantry_consume", s_consumeArguments);

        Assert.False(first.IsError, first.Text);
        var keys = api.Requests.Select(request => request.IdempotencyKey).ToList();
        Assert.Equal(4, keys.Count);
        Assert.NotNull(keys[0]);
        Assert.Single(keys.Take(3).Distinct());
        Assert.NotEqual(keys[0], keys[3]);
        Assert.Single(api.Requests.Select(request => request.Body).Distinct());
    }

    [Fact]
    public async Task Gives_up_after_the_retries()
    {
        var api = new FakeApi().Fails(Consume, HttpStatusCode.BadGateway);

        var (isError, text) = await ConsumeAsync(api);

        Assert.True(isError);
        Assert.Contains("Não foi possível falar com a API", text);
        Assert.Contains("pode ou não ter sido gravada", text);
        Assert.Equal(3, api.Requests.Count);
    }

    [Fact]
    public async Task Timeout_covers_the_retries()
    {
        var api = new FakeApi().Fails(Consume, HttpStatusCode.ServiceUnavailable);

        var (isError, text) = await ConsumeAsync(api, new RetryPolicy
        {
            Timeout = TimeSpan.FromMilliseconds(200),
            Delays = [TimeSpan.FromMinutes(1)],
        });

        Assert.True(isError);
        Assert.Contains("não respondeu a tempo", text);
        Assert.Single(api.Requests);
    }

    [Fact]
    public async Task Success_that_is_not_json_is_an_error()
    {
        var api = new FakeApi().Answers(Consume, () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>") });

        var (isError, text) = await ConsumeAsync(api);

        Assert.True(isError);
        Assert.Contains("formato inesperado", text);
    }

    private static async Task<(bool IsError, string Text)> ConsumeAsync(FakeApi api, RetryPolicy? retry = null)
    {
        await using var mcp = await McpHarness.StartAsync(api, retry);
        return await mcp.CallAsync("pantry_consume", s_consumeArguments);
    }
}
