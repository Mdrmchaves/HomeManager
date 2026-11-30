using System.Net;
using System.Net.Http.Json;
using HomeManager.API.Models;
using HomeManager.API.Models.DTOs;
using HomeManager.API.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static HomeManager.API.Tests.FinanceFlows.FinanceFlowSupport;

namespace HomeManager.API.Tests.FinanceFlows;

/// <summary>Scenario 5: foreign-currency transactions and the Frankfurter fake.</summary>
[Collection(ApiCollection.Name)]
public sealed class FxFlowTests(ApiFactory api)
{
    [Fact]
    public async Task Foreign_currency_transaction_stores_the_historical_rate_of_its_date()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 20));
        api.Rates.SetRate("EUR", "BRL", 6.0m);
        api.Rates.SetRate("EUR", "BRL", 6.5m, new DateOnly(2026, 3, 15)); // dated rate wins over the undated one
        var h = await Seed.CreateHouseholdAsync(api);

        var tx = await CreateTxAsync(api.ClientFor(h.User), TxPayload(h.Id, h.AccountId, 10m, "2026-03-15", currency: "EUR"));

        Assert.Equal(6.5m, tx.AppliedRate);
        var stored = await api.QueryAsync(db => db.FinanceTransactions.SingleAsync(t => t.Id == tx.Id));
        Assert.Equal(6.5m, stored.AppliedRate);
        Assert.Equal(10m, stored.Amount); // amount is kept in the original currency
        Assert.Equal("EUR", stored.Currency);
        Assert.Contains("/v1/2026-03-15?base=EUR&symbols=BRL", api.Rates.Calls);
    }

    [Fact]
    public async Task Transaction_in_household_currency_gets_rate_one_without_calling_the_provider()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);

        var tx = await CreateTxAsync(api.ClientFor(h.User), TxPayload(h.Id, h.AccountId, 10m, "2026-03-15"));

        Assert.Equal(1m, tx.AppliedRate);
        Assert.Empty(api.Rates.Calls);
    }

    [Fact]
    public async Task Base_currency_follows_the_household_default_currency()
    {
        await api.ResetAsync();
        api.Rates.SetRate("BRL", "EUR", 0.16m);
        var h = await Seed.CreateHouseholdAsync(api, currency: "EUR");

        var tx = await CreateTxAsync(api.ClientFor(h.User), TxPayload(h.Id, h.AccountId, 100m, "2026-03-15", currency: "BRL"));

        Assert.Equal(0.16m, tx.AppliedRate);
        Assert.Contains("/v1/2026-03-15?base=BRL&symbols=EUR", api.Rates.Calls);
    }

    [Fact]
    public async Task Provider_failure_still_creates_the_transaction_with_null_rate()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 20));
        api.Rates.Fail = true;
        var h = await Seed.CreateHouseholdAsync(api, accountBalance: 1000m);

        var tx = await CreateTxAsync(api.ClientFor(h.User), TxPayload(h.Id, h.AccountId, 10m, "2026-03-15", currency: "USD"));

        Assert.Null(tx.AppliedRate);
        var stored = await api.QueryAsync(db => db.FinanceTransactions.SingleAsync(t => t.Id == tx.Id));
        Assert.Null(stored.AppliedRate);
        Assert.Equal(10m, stored.Amount);
        // The raw foreign amount is applied to the balance regardless of the rate.
        Assert.Equal(990m, await BalanceOf(api, h.AccountId));
    }

    [Fact]
    public async Task Unconfigured_pair_returns_404_from_provider_and_rate_is_null()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);

        var tx = await CreateTxAsync(api.ClientFor(h.User), TxPayload(h.Id, h.AccountId, 10m, "2026-03-15", currency: "USD"));

        Assert.Null(tx.AppliedRate);
        Assert.Single(api.Rates.Calls);
    }

    [Fact]
    public async Task Updating_currency_or_date_refetches_the_rate_snapshot_but_amount_does_not()
    {
        await api.ResetAsync();
        api.Rates.SetRate("EUR", "BRL", 6.0m);
        api.Rates.SetRate("USD", "BRL", 5.0m);
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var tx = await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 10m, "2026-03-15", currency: "EUR"));
        Assert.Equal(6.0m, tx.AppliedRate);
        var callsAfterCreate = api.Rates.Calls.Count;

        await client.PutAsJsonAsync($"/api/finance/transactions/{tx.Id}", new { amount = 20m });
        Assert.Equal(callsAfterCreate, api.Rates.Calls.Count);

        await client.PutAsJsonAsync($"/api/finance/transactions/{tx.Id}", new { currency = "USD" });
        var stored = await api.QueryAsync(db => db.FinanceTransactions.SingleAsync(t => t.Id == tx.Id));
        Assert.Equal(5.0m, stored.AppliedRate);
        Assert.Equal(callsAfterCreate + 1, api.Rates.Calls.Count);
    }

    [Fact]
    public async Task Get_rates_inverts_the_latest_provider_rates_and_keeps_db_fallback_for_missing_ones()
    {
        await api.ResetAsync();
        api.Rates.SetRate("EUR", "BRL", 6.0m); // latest?base=BRL -> EUR = 1/6 -> inverted back to 6
        var h = await Seed.CreateHouseholdAsync(api);

        var res = await api.ClientFor(h.User).GetAsync($"/api/finance/rates?householdId={h.Id}");

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var rates = (await res.Content.ReadFromJsonAsync<ApiResponse<RatesResponse>>())!.Data!.Rates;
        Assert.Equal(1m, rates["BRL"]);
        Assert.Equal(6.0m, rates["EUR"]);
        Assert.Equal(5.5m, rates["USD"]);    // default DB fallback
        Assert.Equal(0.0007m, rates["PYG"]); // default DB fallback
    }

    [Fact]
    public async Task Get_rates_with_provider_failure_returns_the_stored_rates()
    {
        await api.ResetAsync();
        api.Rates.Fail = true;
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var put = await client.PutAsJsonAsync("/api/finance/rates", new
        {
            householdId = h.Id,
            rates = new Dictionary<string, decimal> { ["BRL"] = 1m, ["EUR"] = 7.0m, ["USD"] = 5.1m, ["PYG"] = 0.001m },
        });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var res = await client.GetAsync($"/api/finance/rates?householdId={h.Id}");

        var rates = (await res.Content.ReadFromJsonAsync<ApiResponse<RatesResponse>>())!.Data!.Rates;
        Assert.Equal(7.0m, rates["EUR"]);
        Assert.Equal(5.1m, rates["USD"]);
    }
}
