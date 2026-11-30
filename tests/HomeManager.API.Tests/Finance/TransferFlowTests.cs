using System.Net;
using System.Net.Http.Json;
using HomeManager.API.Tests.Infrastructure;
using static HomeManager.API.Tests.FinanceFlows.FinanceFlowSupport;

namespace HomeManager.API.Tests.FinanceFlows;

/// <summary>Scenario 2: transfers between accounts.</summary>
[Collection(ApiCollection.Name)]
public sealed class TransferFlowTests(ApiFactory api)
{
    [Fact]
    public async Task Transfer_debits_source_credits_destination_and_delete_restores_both()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 20));
        var h = await Seed.CreateHouseholdAsync(api, accountBalance: 1000m);
        var client = api.ClientFor(h.User);
        var savings = await CreateAccountAsync(client, h.Id, "Poupanca", balance: 200m);

        var tx = await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 300m, "2026-03-15", type: "transfer", toAccountId: savings.Id));

        Assert.Equal(700m, await BalanceOf(api, h.AccountId));
        Assert.Equal(500m, await BalanceOf(api, savings.Id));
        Assert.Equal(300m, tx.ToAmount); // defaults to Amount
        // BUG?: only income clears the category on create; a transfer keeps whatever category the client sent.
        Assert.Equal("lf", tx.Category);

        var del = await client.DeleteAsync($"/api/finance/transactions/{tx.Id}");
        Assert.Equal(HttpStatusCode.OK, del.StatusCode);
        Assert.Equal(1000m, await BalanceOf(api, h.AccountId));
        Assert.Equal(200m, await BalanceOf(api, savings.Id));
    }

    [Fact]
    public async Task Transfer_with_explicit_to_amount_credits_that_amount()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 20));
        var h = await Seed.CreateHouseholdAsync(api, accountBalance: 1000m);
        var client = api.ClientFor(h.User);
        var eur = await CreateAccountAsync(client, h.Id, "Conta EUR", currency: "EUR", balance: 0m);

        var tx = await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 600m, "2026-03-15", type: "transfer", toAccountId: eur.Id, toAmount: 100m));

        Assert.Equal(400m, await BalanceOf(api, h.AccountId));
        Assert.Equal(100m, await BalanceOf(api, eur.Id));

        await client.DeleteAsync($"/api/finance/transactions/{tx.Id}");
        Assert.Equal(1000m, await BalanceOf(api, h.AccountId));
        Assert.Equal(0m, await BalanceOf(api, eur.Id));
    }

    [Fact]
    public async Task Editing_transfer_amount_and_destination_rebalances_all_three_accounts()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 20));
        var h = await Seed.CreateHouseholdAsync(api, accountBalance: 1000m);
        var client = api.ClientFor(h.User);
        var a = await CreateAccountAsync(client, h.Id, "A", balance: 0m);
        var b = await CreateAccountAsync(client, h.Id, "B", balance: 0m);

        var tx = await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 100m, "2026-03-15", type: "transfer", toAccountId: a.Id));
        Assert.Equal(900m, await BalanceOf(api, h.AccountId));
        Assert.Equal(100m, await BalanceOf(api, a.Id));

        var res = await client.PutAsJsonAsync($"/api/finance/transactions/{tx.Id}", new { amount = 250m, toAmount = 250m, toAccountId = b.Id });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        Assert.Equal(750m, await BalanceOf(api, h.AccountId));
        Assert.Equal(0m, await BalanceOf(api, a.Id));
        Assert.Equal(250m, await BalanceOf(api, b.Id));
    }

    [Fact]
    public async Task Recalculate_after_transfer_counts_out_and_in_on_each_account()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 20));
        var h = await Seed.CreateHouseholdAsync(api, accountBalance: 0m);
        var client = api.ClientFor(h.User);
        var dest = await CreateAccountAsync(client, h.Id, "Destino", balance: 0m);
        await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 500m, "2026-03-01", type: "income"));
        await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 200m, "2026-03-15", type: "transfer", toAccountId: dest.Id));

        var source = await RecalculateAsync(client, h.AccountId);
        var target = await RecalculateAsync(client, dest.Id);

        Assert.Equal(300m, source.Balance);
        Assert.Equal(200m, target.Balance);
    }

    [Fact]
    public async Task Transfer_without_destination_is_rejected_by_validation()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);

        var res = await api.ClientFor(h.User).PostAsJsonAsync("/api/finance/transactions",
            TxPayload(h.Id, h.AccountId, 10m, "2026-03-15", type: "transfer"));

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }
}
