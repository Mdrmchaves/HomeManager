using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeManager.API.Tests.Infrastructure;

namespace HomeManager.API.Tests;

/// <summary>
/// Locks the HTTP contract of error responses (status + JSON "message") that the Mobile client depends on.
/// User B (household B) is the caller; household A is foreign.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ErrorContractTests(ApiFactory api)
{
    private Seed S => api.Seed;
    private HttpClient Caller => api.ClientFor(S.B.User);

    private static async Task<string?> MessageOf(HttpResponseMessage res)
    {
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        Assert.False(doc.RootElement.GetProperty("success").GetBoolean());
        Assert.False(doc.RootElement.TryGetProperty("errorCode", out _)); // ErrorCode is internal ([JsonIgnore])
        return doc.RootElement.GetProperty("message").GetString();
    }

    [Fact]
    public async Task Finance_accounts_of_foreign_household_is_403_without_body()
    {
        var res = await Caller.GetAsync($"/api/finance/accounts?householdId={S.A.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Fact]
    public async Task Finance_update_foreign_account_is_403()
    {
        var res = await Caller.PutAsJsonAsync($"/api/finance/accounts/{S.A.AccountId}", new { name = "x" });

        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Fact]
    public async Task Finance_get_unknown_transaction_is_404_with_message()
    {
        var res = await Caller.GetAsync($"/api/finance/transactions/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Equal("Transaction not found", await MessageOf(res));
    }

    [Fact]
    public async Task Finance_create_transaction_with_foreign_account_is_404_with_message()
    {
        var body = new
        {
            householdId = S.B.Id, accountId = S.A.AccountId, description = "x", amount = 1m,
            currency = "BRL", date = "2026-11-15", type = "expense", category = "lf",
        };
        var res = await Caller.PostAsJsonAsync("/api/finance/transactions", body);

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Equal("Account not found", await MessageOf(res));
    }

    [Fact]
    public async Task Finance_dashboard_with_invalid_month_is_400_with_message()
    {
        var res = await Caller.GetAsync($"/api/finance/dashboard?householdId={S.B.Id}&month=not-a-month");

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Equal("Month must be in YYYY-MM format", await MessageOf(res));
    }

    [Fact]
    public async Task Tasks_create_in_foreign_household_is_403_and_get_foreign_task_is_404()
    {
        var create = await Caller.PostAsJsonAsync("/api/tasks", new { householdId = S.A.Id, title = "x" });
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);

        var get = await Caller.GetAsync($"/api/tasks/{S.A.TaskId}");
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
    }

    [Fact]
    public async Task Inventory_create_item_with_foreign_location_is_404_with_message()
    {
        var res = await Caller.PostAsJsonAsync("/api/inventory/items",
            new { householdId = S.B.Id, name = "x", locationId = S.A.LocationId });

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Equal("Not found", await MessageOf(res));
    }
}
