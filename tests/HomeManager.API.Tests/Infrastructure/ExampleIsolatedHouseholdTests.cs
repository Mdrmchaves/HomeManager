using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;

namespace HomeManager.API.Tests.Infrastructure;

/// <summary>
/// Reference for integration tests: own household via <see cref="Seed.CreateHouseholdAsync"/>,
/// <see cref="ApiFactory.ResetAsync"/> first, then drive <see cref="ApiFactory.Clock"/> and <see cref="ApiFactory.Rates"/>.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ExampleIsolatedHouseholdTests(ApiFactory api)
{
    [Fact]
    public async Task Eur_expense_in_brl_household_stores_the_fake_rate_and_credit_card_ref_month_follows_close_day()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(new DateTimeOffset(2026, 3, 20, 12, 0, 0, TimeSpan.Zero));
        api.Rates.SetRate("EUR", "BRL", 6.0m);
        var h = await Seed.CreateHouseholdAsync(api, cardCloseDay: 10);

        var res = await api.ClientFor(h.User).PostAsJsonAsync("/api/finance/transactions", new
        {
            householdId = h.Id,
            accountId = h.CardId,
            description = "Compra em euro",
            amount = 10m,
            currency = "EUR",
            date = "2026-03-15",
            type = "expense",
            category = "lf",
        });

        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var tx = await api.QueryAsync(db => db.FinanceTransactions.SingleAsync(t => t.HouseholdId == h.Id));
        Assert.Equal(6.0m, tx.AppliedRate);
        Assert.Equal("2026-04", tx.RefMonth); // day 15 > closeDay 10
        Assert.Equal(new DateTime(2026, 3, 20, 12, 0, 0, DateTimeKind.Utc), tx.CreatedAt);
        Assert.Contains(api.Rates.Calls, c => c.StartsWith("/v1/2026-03-15?base=EUR&symbols=BRL"));
    }

    [Fact]
    public async Task Rates_failure_mode_leaves_applied_rate_null()
    {
        await api.ResetAsync();
        api.Rates.Fail = true;
        var h = await Seed.CreateHouseholdAsync(api);

        var res = await api.ClientFor(h.User).PostAsJsonAsync("/api/finance/transactions", new
        {
            householdId = h.Id, accountId = h.AccountId, description = "x", amount = 1m, currency = "USD",
            date = "2026-03-15", type = "expense", category = "lf",
        });

        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var tx = await api.QueryAsync(db => db.FinanceTransactions.SingleAsync(t => t.HouseholdId == h.Id));
        Assert.Null(tx.AppliedRate);
    }
}
