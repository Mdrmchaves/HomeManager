using System.Net;
using System.Net.Http.Json;
using HomeManager.API.Models;
using HomeManager.API.Models.DTOs;
using HomeManager.API.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace HomeManager.API.Tests.FinanceFlows;

/// <summary>Private helpers shared by the Finance flow tests (payload builders, HTTP wrappers, state readers).</summary>
internal static class FinanceFlowSupport
{
    public static object TxPayload(
        Guid householdId, Guid? accountId, decimal amount, string date,
        string type = "expense", string currency = "BRL", string? category = "lf",
        Guid? toAccountId = null, decimal? toAmount = null, string? refMonth = null,
        Guid? planningItemId = null, string description = "tx") => new
    {
        householdId,
        accountId,
        description,
        amount,
        currency,
        date,
        type,
        category = type == "income" ? null : category,
        refMonth,
        toAccountId,
        toAmount,
        planningItemId,
    };

    public static async Task<TransactionResponse> CreateTxAsync(HttpClient client, object payload)
    {
        var res = await client.PostAsJsonAsync("/api/finance/transactions", payload);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<ApiResponse<TransactionResponse>>();
        return body!.Data!;
    }

    public static async Task<List<TransactionResponse>> ListTxAsync(HttpClient client, Guid householdId, string query = "")
    {
        var res = await client.GetAsync($"/api/finance/transactions?householdId={householdId}{query}");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<ApiResponse<PagedResponse<TransactionResponse>>>();
        return body!.Data!.Items;
    }

    public static Task<decimal> BalanceOf(ApiFactory api, Guid accountId) =>
        api.QueryAsync(async db => (await db.FinanceAccounts.Where(a => a.Id == accountId).Select(a => a.Balance).SingleAsync()) ?? 0m);

    public static async Task<AccountResponse> RecalculateAsync(HttpClient client, Guid accountId)
    {
        var res = await client.PostAsync($"/api/finance/accounts/{accountId}/recalculate", null);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<ApiResponse<AccountResponse>>();
        return body!.Data!;
    }

    public static async Task<AccountResponse> CreateAccountAsync(
        HttpClient client, Guid householdId, string name, string type = "account", string currency = "BRL",
        int? closeDay = null, bool closeMonthIsNext = false, int? dueDay = null, decimal? limit = null, decimal? balance = null)
    {
        var res = await client.PostAsJsonAsync("/api/finance/accounts", new
        {
            householdId, name, currency, type, closeDay, closeMonthIsNext, dueDay, limit, balance,
        });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<ApiResponse<AccountResponse>>();
        return body!.Data!;
    }

    public static DateTimeOffset Utc(int y, int m, int d, int h = 12) => new(y, m, d, h, 0, 0, TimeSpan.Zero);
}
