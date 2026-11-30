using System.Net;
using System.Net.Http.Json;
using HomeManager.API.Tests.Infrastructure;
using static HomeManager.API.Tests.FinanceFlows.FinanceFlowSupport;

namespace HomeManager.API.Tests.FinanceFlows;

/// <summary>Scenarios 1 and 9: balance adjustment on create/edit/delete, recalculate, and listing order.</summary>
[Collection(ApiCollection.Name)]
public sealed class BalanceFlowTests(ApiFactory api)
{
    [Fact]
    public async Task Expense_create_edit_delete_updates_account_balance()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 20));
        var h = await Seed.CreateHouseholdAsync(api, accountBalance: 1000m);
        var client = api.ClientFor(h.User);

        var tx = await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 100m, "2026-03-15"));
        Assert.Equal(900m, await BalanceOf(api, h.AccountId));

        var upd = await client.PutAsJsonAsync($"/api/finance/transactions/{tx.Id}", new { amount = 250m });
        Assert.Equal(HttpStatusCode.OK, upd.StatusCode);
        Assert.Equal(750m, await BalanceOf(api, h.AccountId));

        var del = await client.DeleteAsync($"/api/finance/transactions/{tx.Id}");
        Assert.Equal(HttpStatusCode.OK, del.StatusCode);
        Assert.Equal(1000m, await BalanceOf(api, h.AccountId));
    }

    [Fact]
    public async Task Income_increases_balance_and_deleting_it_reverts()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 20));
        var h = await Seed.CreateHouseholdAsync(api, accountBalance: 100m);
        var client = api.ClientFor(h.User);

        var tx = await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 500m, "2026-03-05", type: "income"));
        Assert.Equal(600m, await BalanceOf(api, h.AccountId));

        await client.DeleteAsync($"/api/finance/transactions/{tx.Id}");
        Assert.Equal(100m, await BalanceOf(api, h.AccountId));
    }

    [Fact]
    public async Task Changing_type_or_account_reverses_old_effect_and_applies_new()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 20));
        var h = await Seed.CreateHouseholdAsync(api, accountBalance: 1000m);
        var client = api.ClientFor(h.User);
        var other = await CreateAccountAsync(client, h.Id, "Poupanca", balance: 50m);

        var tx = await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 100m, "2026-03-15"));
        Assert.Equal(900m, await BalanceOf(api, h.AccountId));

        // expense -> income on the same account: -100 reversed, +100 applied
        await client.PutAsJsonAsync($"/api/finance/transactions/{tx.Id}", new { type = "income" });
        Assert.Equal(1100m, await BalanceOf(api, h.AccountId));

        // move to another account
        await client.PutAsJsonAsync($"/api/finance/transactions/{tx.Id}", new { accountId = other.Id });
        Assert.Equal(1000m, await BalanceOf(api, h.AccountId));
        Assert.Equal(150m, await BalanceOf(api, other.Id));
    }

    [Fact]
    public async Task Recalculate_matches_incremental_balance_when_account_started_at_zero()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 20));
        var h = await Seed.CreateHouseholdAsync(api, accountBalance: 0m);
        var client = api.ClientFor(h.User);

        await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 1000m, "2026-03-01", type: "income"));
        var e1 = await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 300m, "2026-03-10"));
        await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 120m, "2026-03-12"));
        await client.PutAsJsonAsync($"/api/finance/transactions/{e1.Id}", new { amount = 200m });

        var incremental = await BalanceOf(api, h.AccountId);
        Assert.Equal(680m, incremental);

        var recalculated = await RecalculateAsync(client, h.AccountId);
        Assert.Equal(incremental, recalculated.Balance);
        Assert.Equal(680m, await BalanceOf(api, h.AccountId));
    }

    [Fact]
    public async Task Recalculate_ignores_the_opening_balance()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 20));
        var h = await Seed.CreateHouseholdAsync(api, accountBalance: 1000m);
        var client = api.ClientFor(h.User);

        await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 100m, "2026-03-15"));
        Assert.Equal(900m, await BalanceOf(api, h.AccountId));

        var recalculated = await RecalculateAsync(client, h.AccountId);

        // BUG?: recalculate sums only transactions (income - expenses - transfers out + transfers in), so a
        // non-zero opening balance is lost: 900 incremental becomes -100 after recalculation.
        Assert.Equal(-100m, recalculated.Balance);
    }

    [Fact]
    public async Task Recalculate_on_unknown_account_returns_404()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);

        var res = await api.ClientFor(h.User).PostAsync($"/api/finance/accounts/{Guid.NewGuid()}/recalculate", null);

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task List_transactions_is_ordered_by_date_descending_then_created_at_descending()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 20, 10));
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);

        // Inserted deliberately out of date order
        await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 10m, "2026-03-05", description: "mid"));
        await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 10m, "2026-03-18", description: "newest"));
        await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 10m, "2026-03-01", description: "oldest"));
        api.Clock.SetUtcNow(Utc(2026, 3, 20, 11));
        await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 10m, "2026-03-05", description: "mid-later"));

        var items = await ListTxAsync(client, h.Id);

        Assert.Equal(["newest", "mid-later", "mid", "oldest"], items.Select(t => t.Description).ToArray());
    }

    [Fact]
    public async Task List_transactions_filters_by_month_and_type()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 20));
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 10m, "2026-02-10", description: "feb"));
        await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 10m, "2026-03-10", description: "mar"));
        await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 70m, "2026-03-11", type: "income", description: "mar-inc"));

        var march = await ListTxAsync(client, h.Id, "&month=2026-03");
        var incomes = await ListTxAsync(client, h.Id, "&type=income");

        Assert.Equal(["mar-inc", "mar"], march.Select(t => t.Description).ToArray());
        Assert.Single(incomes);
    }
}
