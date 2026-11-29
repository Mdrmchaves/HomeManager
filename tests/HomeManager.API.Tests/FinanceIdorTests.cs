using System.Net;
using System.Net.Http.Json;
using HomeManager.API.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace HomeManager.API.Tests;

/// <summary>User B (household B) tries to touch household A's accounts, planning items and transactions.</summary>
[Collection(ApiCollection.Name)]
public sealed class FinanceIdorTests(ApiFactory api)
{
    private Seed S => api.Seed;
    private HttpClient Attacker => api.ClientFor(S.B.User);

    private object NewTx(Guid? accountId = null, Guid? toAccountId = null, Guid? planningItemId = null, string type = "expense") => new
    {
        householdId = S.B.Id,
        accountId,
        description = "ataque",
        amount = 500m,
        currency = "BRL",
        date = "2026-11-15",
        type,
        category = type == "expense" ? "lf" : null,
        toAccountId,
        planningItemId,
    };

    private Task<decimal?> BalanceOf(Guid accountId) =>
        api.QueryAsync(db => db.FinanceAccounts.Where(a => a.Id == accountId).Select(a => a.Balance).SingleAsync());

    private Task<int> InstallmentsPaidOf(Guid planningItemId) =>
        api.QueryAsync(db => db.FinancePlanningItems.Where(p => p.Id == planningItemId).Select(p => p.InstallmentsPaid).SingleAsync());

    // ── Create ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task Create_with_foreign_account_returns_404_and_keeps_victim_balance()
    {
        var res = await Attacker.PostAsJsonAsync("/api/finance/transactions", NewTx(accountId: S.A.AccountId));

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Equal(Seed.InitialBalance, await BalanceOf(S.A.AccountId));
    }

    [Fact]
    public async Task Create_transfer_to_foreign_account_returns_404_and_keeps_victim_balance()
    {
        var res = await Attacker.PostAsJsonAsync("/api/finance/transactions",
            NewTx(accountId: S.B.SecondAccountId, toAccountId: S.A.AccountId, type: "transfer"));

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Equal(Seed.InitialBalance, await BalanceOf(S.A.AccountId));
    }

    [Fact]
    public async Task Create_with_foreign_planning_item_returns_404_and_keeps_victim_installments()
    {
        var res = await Attacker.PostAsJsonAsync("/api/finance/transactions",
            NewTx(accountId: S.B.SecondAccountId, planningItemId: S.A.PlanningItemId));

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Equal(Seed.InitialInstallmentsPaid, await InstallmentsPaidOf(S.A.PlanningItemId));
    }

    [Fact]
    public async Task Create_in_foreign_household_returns_403()
    {
        var body = new { householdId = S.A.Id, description = "x", amount = 1m, currency = "BRL", date = "2026-11-15", type = "expense" };
        var res = await Attacker.PostAsJsonAsync("/api/finance/transactions", body);

        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    // ── Update own transaction pointing at foreign entities ──────────────────

    [Fact]
    public async Task Update_own_tx_with_foreign_account_returns_404_and_keeps_victim_balance()
    {
        var res = await Attacker.PutAsJsonAsync($"/api/finance/transactions/{S.B.TransactionId}", new { accountId = S.A.AccountId, amount = 999m });

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Equal(Seed.InitialBalance, await BalanceOf(S.A.AccountId));
    }

    [Fact]
    public async Task Update_own_tx_to_transfer_into_foreign_account_returns_404_and_keeps_victim_balance()
    {
        var res = await Attacker.PutAsJsonAsync($"/api/finance/transactions/{S.B.TransactionId}",
            new { type = "transfer", toAccountId = S.A.AccountId, toAmount = 999m });

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Equal(Seed.InitialBalance, await BalanceOf(S.A.AccountId));
    }

    [Fact]
    public async Task Update_own_tx_with_foreign_planning_item_returns_404_and_keeps_victim_installments()
    {
        var res = await Attacker.PutAsJsonAsync($"/api/finance/transactions/{S.B.TransactionId}", new { planningItemId = S.A.PlanningItemId });

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Equal(Seed.InitialInstallmentsPaid, await InstallmentsPaidOf(S.A.PlanningItemId));
    }

    // ── Direct access to the victim's transaction ────────────────────────────

    [Fact]
    public async Task Get_put_delete_foreign_tx_return_403()
    {
        var url = $"/api/finance/transactions/{S.A.TransactionId}";

        Assert.Equal(HttpStatusCode.Forbidden, (await Attacker.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Attacker.PutAsJsonAsync(url, new { amount = 1m })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Attacker.DeleteAsync(url)).StatusCode);
        Assert.True(await api.QueryAsync(db => db.FinanceTransactions.AnyAsync(t => t.Id == S.A.TransactionId && t.Amount == 10m)));
    }

    // ── Positive controls: same-household references still work ──────────────

    [Fact]
    public async Task Create_and_update_with_own_entities_succeed()
    {
        var create = await Attacker.PostAsJsonAsync("/api/finance/transactions", NewTx(accountId: S.B.SecondAccountId, planningItemId: S.B.PlanningItemId));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        var update = await Attacker.PutAsJsonAsync($"/api/finance/transactions/{S.B.TransactionId}", new { accountId = S.B.SecondAccountId });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
    }
}
