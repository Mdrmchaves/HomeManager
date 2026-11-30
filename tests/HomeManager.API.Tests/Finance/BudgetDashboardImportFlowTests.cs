using System.Net;
using System.Net.Http.Json;
using HomeManager.API.Models;
using HomeManager.API.Models.DTOs;
using HomeManager.API.Services.Finance;
using HomeManager.API.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static HomeManager.API.Tests.FinanceFlows.FinanceFlowSupport;

namespace HomeManager.API.Tests.FinanceFlows;

/// <summary>Scenarios 6, 7 and 8: budget upsert/get, dashboard totals and imports.</summary>
[Collection(ApiCollection.Name)]
public sealed class BudgetDashboardImportFlowTests(ApiFactory api)
{
    private static Dictionary<string, decimal> Goals(decimal lf = 0, decimal cf = 0, decimal co = 0, decimal mt = 0, decimal pr = 0, decimal es = 0) =>
        new() { ["lf"] = lf, ["cf"] = cf, ["co"] = co, ["mt"] = mt, ["pr"] = pr, ["es"] = es };

    private async Task<BudgetResponse> GetBudgetAsync(HttpClient client, Guid householdId)
    {
        var res = await client.GetAsync($"/api/finance/budget?householdId={householdId}");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<ApiResponse<BudgetResponse>>())!.Data!;
    }

    // ── Scenario 6: budget ────────────────────────────────────────────────────

    [Fact]
    public async Task Get_budget_without_a_saved_budget_returns_zeroed_default()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);

        var budget = await GetBudgetAsync(api.ClientFor(h.User), h.Id);

        Assert.Equal(Guid.Empty, budget.Id);
        Assert.Equal(0m, budget.Income);
        Assert.Equal("BRL", budget.IncomeCurrency);
        Assert.Equal(6, budget.Goals.Count);
        Assert.All(budget.Goals.Values, v => Assert.Equal(0m, v));
    }

    [Fact]
    public async Task Upsert_budget_without_income_creates_it_with_zero_income_then_get_returns_goals()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 20));
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);

        var put = await client.PutAsJsonAsync("/api/finance/budget", new { householdId = h.Id, goals = Goals(lf: 10, cf: 40) });

        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var budget = await GetBudgetAsync(client, h.Id);
        Assert.NotEqual(Guid.Empty, budget.Id);
        Assert.Equal(0m, budget.Income);
        Assert.Equal("BRL", budget.IncomeCurrency);
        Assert.Equal(10m, budget.Goals["lf"]);
        Assert.Equal(40m, budget.Goals["cf"]);
        Assert.Equal(Utc(2026, 3, 20).UtcDateTime, budget.UpdatedAt);
    }

    [Fact]
    public async Task Upsert_budget_with_income_stores_it_on_creation_but_later_upserts_do_not_change_it()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);

        await client.PutAsJsonAsync("/api/finance/budget", new { householdId = h.Id, goals = Goals(lf: 10), income = 5000m, incomeCurrency = "EUR" });
        var first = await GetBudgetAsync(client, h.Id);
        Assert.Equal(5000m, first.Income);
        Assert.Equal("EUR", first.IncomeCurrency);

        api.Clock.SetUtcNow(Utc(2026, 7, 1));
        await client.PutAsJsonAsync("/api/finance/budget", new { householdId = h.Id, goals = Goals(lf: 25, pr: 5), income = 9000m });
        var second = await GetBudgetAsync(client, h.Id);

        // BUG?: on update only Goals/UpdatedAt are written; Income and IncomeCurrency sent in the request are
        // silently ignored (same id, income still 5000). CLAUDE.md documents these columns as orphan tech debt.
        Assert.Equal(first.Id, second.Id);
        Assert.Equal(5000m, second.Income);
        Assert.Equal(25m, second.Goals["lf"]);
        Assert.Equal(5m, second.Goals["pr"]);
        Assert.Equal(0m, second.Goals["cf"]); // goals are replaced wholesale
        Assert.Equal(1, await api.QueryAsync(db => db.FinanceBudgets.CountAsync(b => b.HouseholdId == h.Id)));
    }

    [Fact]
    public async Task Upsert_budget_rejects_unknown_goal_keys_and_out_of_range_values()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);

        var badKey = await client.PutAsJsonAsync("/api/finance/budget",
            new { householdId = h.Id, goals = new Dictionary<string, decimal> { ["xx"] = 10m } });
        var badValue = await client.PutAsJsonAsync("/api/finance/budget", new { householdId = h.Id, goals = Goals(lf: 101) });
        var negativeIncome = await client.PutAsJsonAsync("/api/finance/budget", new { householdId = h.Id, goals = Goals(), income = -1m });

        Assert.Equal(HttpStatusCode.BadRequest, badKey.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badValue.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, negativeIncome.StatusCode);
        Assert.Equal(0, await api.QueryAsync(db => db.FinanceBudgets.CountAsync(b => b.HouseholdId == h.Id)));
    }

    // ── Scenario 7: dashboard ─────────────────────────────────────────────────

    [Fact]
    public async Task Dashboard_totals_categories_invoices_and_history_match_seeded_transactions()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 25));
        api.Rates.SetRate("EUR", "BRL", 6m);
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var card = await CreateAccountAsync(client, h.Id, "Cartao limite", type: "cc", closeDay: 10, limit: 500m);
        await client.PutAsJsonAsync("/api/finance/budget", new { householdId = h.Id, goals = Goals(lf: 10, cf: 20) });

        // Feb 2026 (history only)
        await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 100m, "2026-02-10", category: "lf"));
        // Mar 2026
        await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 5000m, "2026-03-01", type: "income"));
        await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 200m, "2026-03-02", category: "lf"));
        await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 300m, "2026-03-03", category: "cf"));
        await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 10m, "2026-03-04", currency: "EUR", category: "lf")); // 60 BRL
        await CreateTxAsync(client, TxPayload(h.Id, card.Id, 600m, "2026-03-05", category: "co"));                      // invoice 2026-03
        await CreateTxAsync(client, TxPayload(h.Id, card.Id, 77m, "2026-03-20", category: "co"));                       // -> 2026-04, excluded
        await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 999m, "2026-03-06", type: "transfer", toAccountId: card.Id)); // ignored

        var res = await client.GetAsync($"/api/finance/dashboard?householdId={h.Id}&month=2026-03");

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var d = (await res.Content.ReadFromJsonAsync<ApiResponse<DashboardResponse>>())!.Data!;
        Assert.Equal("2026-03", d.Month);
        Assert.Equal("BRL", d.BaseCurrency);
        Assert.Equal(5000m, d.TotalIncome);
        Assert.Equal(1160m, d.TotalExpenses); // 200 + 300 + 60 + 600
        Assert.Equal(3840m, d.Balance);

        var lf = d.ByCategory.Single(c => c.Category == "lf");
        Assert.Equal(260m, lf.Total);
        Assert.Equal(500m, lf.Budget);      // 10% of the real income (5000)
        Assert.Equal(52.0m, lf.UsedPercent);
        var cf = d.ByCategory.Single(c => c.Category == "cf");
        Assert.Equal(300m, cf.Total);
        Assert.Equal(1000m, cf.Budget);
        Assert.Equal(30.0m, cf.UsedPercent);
        var co = d.ByCategory.Single(c => c.Category == "co");
        Assert.Equal(600m, co.Total);
        Assert.Equal(0m, co.Budget);
        Assert.Equal(0m, co.UsedPercent);
        Assert.Equal(6, d.ByCategory.Count);

        var invoices = d.Invoices.Where(i => i.AccountId == card.Id).ToList();
        var invoice = Assert.Single(invoices);
        Assert.Equal(600m, invoice.InvoiceTotal);
        Assert.Equal(500m, invoice.Limit);
        Assert.Equal(100m, invoice.UsedPercent); // capped at 100
        Assert.True(invoice.IsOverLimit);
        Assert.Contains(d.Invoices, i => i.AccountId == h.CardId && i.InvoiceTotal == 0m && i.Limit is null && !i.IsOverLimit);

        Assert.Equal(["2025-10", "2025-11", "2025-12", "2026-01", "2026-02", "2026-03"], d.History.Select(p => p.Month).ToArray());
        Assert.Equal(100m, d.History.Single(p => p.Month == "2026-02").Expenses);
        Assert.Equal(0m, d.History.Single(p => p.Month == "2026-02").Income);
        Assert.Equal(5000m, d.History.Single(p => p.Month == "2026-03").Income);
        Assert.Equal(1160m, d.History.Single(p => p.Month == "2026-03").Expenses);
        Assert.Equal(0m, d.History.Single(p => p.Month == "2026-01").Expenses);
    }

    [Fact]
    public async Task Dashboard_for_a_month_without_transactions_is_all_zeros()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);

        var res = await api.ClientFor(h.User).GetAsync($"/api/finance/dashboard?householdId={h.Id}&month=2026-08");

        var d = (await res.Content.ReadFromJsonAsync<ApiResponse<DashboardResponse>>())!.Data!;
        Assert.Equal(0m, d.TotalIncome);
        Assert.Equal(0m, d.TotalExpenses);
        Assert.Equal(0m, d.Balance);
        Assert.All(d.ByCategory, c => Assert.Equal(0m, c.Total));
        Assert.Equal(6, d.History.Count);
    }

    [Theory]
    [InlineData("2026-3")]
    [InlineData("202603")]
    [InlineData("march")]
    public async Task Dashboard_with_malformed_month_returns_400(string month)
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);

        var res = await api.ClientFor(h.User).GetAsync($"/api/finance/dashboard?householdId={h.Id}&month={month}");

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    // ── Scenario 8: import ────────────────────────────────────────────────────

    [Fact]
    public async Task Import_transactions_with_valid_payload_creates_them_and_updates_balances()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 20));
        var h = await Seed.CreateHouseholdAsync(api, cardCloseDay: 10, accountBalance: 1000m);
        var client = api.ClientFor(h.User);

        var res = await client.PostAsJsonAsync("/api/finance/transactions/import", new
        {
            householdId = h.Id,
            transactions = new object[]
            {
                new { accountId = h.AccountId, description = "Salario", amount = 3000m, currency = "BRL", date = "2026-03-01", type = "income", category = (string?)null, refMonth = (string?)null },
                new { accountId = h.AccountId, description = "Mercado", amount = 250m, currency = "BRL", date = "2026-03-02", type = "expense", category = "cf", refMonth = (string?)null },
                new { accountId = h.CardId, description = "Cinema", amount = 80m, currency = "BRL", date = "2026-03-15", type = "expense", category = "lf", refMonth = (string?)null },
            },
        });

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var result = (await res.Content.ReadFromJsonAsync<ApiResponse<ImportResult>>())!.Data!;
        Assert.Equal(3, result.Imported);
        Assert.Equal(0, result.Skipped);

        var stored = await api.QueryAsync(db => db.FinanceTransactions.Where(t => t.HouseholdId == h.Id).ToListAsync());
        Assert.Equal(3, stored.Count);
        Assert.Equal("2026-04", stored.Single(t => t.Description == "Cinema").RefMonth); // day 15 > close day 10
        Assert.Equal("2026-03", stored.Single(t => t.Description == "Mercado").RefMonth);
        Assert.Null(stored.Single(t => t.Description == "Salario").Category);
        Assert.Equal(3750m, await BalanceOf(api, h.AccountId)); // 1000 + 3000 - 250
        Assert.Equal(-80m, await BalanceOf(api, h.CardId));      // card balance also moves (null treated as 0)
        // Imported transactions do not fetch exchange rates.
        Assert.Empty(api.Rates.Calls);
        Assert.All(stored, t => Assert.Null(t.AppliedRate));
    }

    [Fact]
    public async Task Import_transactions_with_foreign_household_account_keeps_the_row_but_drops_the_account()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api, accountBalance: 100m);
        var other = await Seed.CreateHouseholdAsync(api, accountBalance: 100m);

        var res = await api.ClientFor(h.User).PostAsJsonAsync("/api/finance/transactions/import", new
        {
            householdId = h.Id,
            transactions = new object[]
            {
                new { accountId = h.AccountId, description = "ok-1", amount = 10m, currency = "BRL", date = "2026-03-02", type = "expense", category = "lf", refMonth = (string?)null },
                new { accountId = other.AccountId, description = "foreign-account", amount = 50m, currency = "BRL", date = "2026-03-03", type = "expense", category = "lf", refMonth = (string?)null },
                new { accountId = h.AccountId, description = "ok-2", amount = 20m, currency = "BRL", date = "2026-03-04", type = "expense", category = "lf", refMonth = (string?)null },
            },
        });

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var result = (await res.Content.ReadFromJsonAsync<ApiResponse<ImportResult>>())!.Data!;
        Assert.Equal(3, result.Imported);
        Assert.Equal(0, result.Skipped);
        var foreign = await api.QueryAsync(db => db.FinanceTransactions.SingleAsync(t => t.HouseholdId == h.Id && t.Description == "foreign-account"));
        Assert.Null(foreign.AccountId);
        Assert.Equal(70m, await BalanceOf(api, h.AccountId));
        Assert.Equal(100m, await BalanceOf(api, other.AccountId)); // untouched
    }

    [Fact]
    public async Task Import_transactions_with_unknown_type_in_the_middle_is_imported_without_validation()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api, accountBalance: 1000m);

        var res = await api.ClientFor(h.User).PostAsJsonAsync("/api/finance/transactions/import", new
        {
            householdId = h.Id,
            transactions = new object[]
            {
                new { accountId = h.AccountId, description = "first", amount = 100m, currency = "BRL", date = "2026-03-02", type = "expense", category = "lf", refMonth = (string?)null },
                new { accountId = h.AccountId, description = "weird", amount = -5m, currency = "XXX", date = "2026-03-03", type = "bogus", category = "zz", refMonth = "garbage" },
                new { accountId = h.AccountId, description = "last", amount = 200m, currency = "BRL", date = "2026-03-04", type = "expense", category = "lf", refMonth = (string?)null },
            },
        });

        // BUG?: ImportTransactions has no validator and the service never skips items (Skipped is always 0).
        // Invalid type/currency/category/refMonth and a negative amount are persisted as-is, and any type other
        // than "income" is treated as an expense for the balance (-(-5) = +5 here).
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var result = (await res.Content.ReadFromJsonAsync<ApiResponse<ImportResult>>())!.Data!;
        Assert.Equal(3, result.Imported);
        Assert.Equal(0, result.Skipped);
        var weird = await api.QueryAsync(db => db.FinanceTransactions.SingleAsync(t => t.HouseholdId == h.Id && t.Description == "weird"));
        Assert.Equal("bogus", weird.Type);
        Assert.Equal("garbage", weird.RefMonth);
        Assert.Equal(705m, await BalanceOf(api, h.AccountId)); // 1000 - 100 + 5 - 200
    }

    [Fact]
    public async Task Import_transactions_with_null_description_fails_model_binding_and_imports_nothing()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api, accountBalance: 1000m);

        var res = await api.ClientFor(h.User).PostAsJsonAsync("/api/finance/transactions/import", new
        {
            householdId = h.Id,
            transactions = new object[]
            {
                new { accountId = h.AccountId, description = "first", amount = 100m, currency = "BRL", date = "2026-03-02", type = "expense", category = "lf", refMonth = (string?)null },
                new { accountId = h.AccountId, description = (string?)null, amount = 5m, currency = "BRL", date = "2026-03-03", type = "expense", category = "lf", refMonth = (string?)null },
            },
        });

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Equal(0, await api.QueryAsync(db => db.FinanceTransactions.CountAsync(t => t.HouseholdId == h.Id)));
        Assert.Equal(1000m, await BalanceOf(api, h.AccountId));
    }

    [Fact]
    public async Task Import_accounts_skips_invalid_items_and_creates_the_valid_ones()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 20));
        var h = await Seed.CreateHouseholdAsync(api);

        var res = await api.ClientFor(h.User).PostAsJsonAsync("/api/finance/accounts/import", new
        {
            householdId = h.Id,
            accounts = new object[]
            {
                new { name = "Carteira", currency = "BRL", type = "account", closeDay = (int?)null, closeMonthIsNext = false, dueDay = (int?)null, limit = (decimal?)null, balance = (decimal?)150m },
                new { name = "", currency = "BRL", type = "account", closeDay = (int?)null, closeMonthIsNext = false, dueDay = (int?)null, limit = (decimal?)null, balance = (decimal?)null },
                new { name = "Visa", currency = "BRL", type = "cc", closeDay = (int?)5, closeMonthIsNext = true, dueDay = (int?)15, limit = (decimal?)2000m, balance = (decimal?)null },
                new { name = "Libra", currency = "GBP", type = "account", closeDay = (int?)null, closeMonthIsNext = false, dueDay = (int?)null, limit = (decimal?)null, balance = (decimal?)null },
                new { name = "Cofre", currency = "USD", type = "savings", closeDay = (int?)null, closeMonthIsNext = false, dueDay = (int?)null, limit = (decimal?)null, balance = (decimal?)null },
            },
        });

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var result = (await res.Content.ReadFromJsonAsync<ApiResponse<ImportResult>>())!.Data!;
        Assert.Equal(2, result.Imported);
        Assert.Equal(3, result.Skipped);

        var accounts = await api.QueryAsync(db => db.FinanceAccounts.Where(a => a.HouseholdId == h.Id && (a.Name == "Carteira" || a.Name == "Visa" || a.Name == "Libra" || a.Name == "Cofre")).ToListAsync());
        Assert.Equal(["Carteira", "Visa"], accounts.Select(a => a.Name).Order().ToArray());
        var visa = accounts.Single(a => a.Name == "Visa");
        Assert.Equal(5, visa.CloseDay);
        Assert.True(visa.CloseMonthIsNext);
        Assert.Equal(2000m, visa.Limit);
        // Import does not create the card payment recurrence (unlike POST /accounts with a due day).
        Assert.Null(visa.TaskRecurrenceId);
        Assert.Equal(150m, accounts.Single(a => a.Name == "Carteira").Balance);
    }

    [Fact]
    public async Task Import_into_a_household_the_user_does_not_belong_to_is_rejected()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var outsider = await Seed.CreateHouseholdAsync(api);

        var res = await api.ClientFor(outsider.User).PostAsJsonAsync("/api/finance/transactions/import", new
        {
            householdId = h.Id,
            transactions = Array.Empty<object>(),
        });

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }
}
