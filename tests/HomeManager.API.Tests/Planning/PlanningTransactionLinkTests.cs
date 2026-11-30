using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeManager.API.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static HomeManager.API.Tests.Planning.Support.PlanningTestSupport;

namespace HomeManager.API.Tests.Planning;

/// <summary>Linking a finance transaction to a planning item (planningItemId).</summary>
[Collection(ApiCollection.Name)]
public sealed class PlanningTransactionLinkTests(ApiFactory api)
{
    private static object Tx(IsolatedHousehold h, Guid? planningItemId, string date = "2026-06-15", Guid? accountId = null) => new
    {
        householdId = h.Id, accountId = accountId ?? h.AccountId, description = "Pagamento", amount = 100m, currency = "BRL",
        date, type = "expense", category = "lf", planningItemId,
    };

    private async Task<IsolatedHousehold> SetupAsync()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc("2026-06-15T15:00:00Z"));
        return await Seed.CreateHouseholdAsync(api);
    }

    [Fact]
    public async Task Create_transaction_with_planning_item_id_persists_the_link()
    {
        var h = await SetupAsync();
        var itemId = await CreateItemAsync(api, h, FixedBody(h));

        var res = await api.ClientFor(h.User).PostAsJsonAsync("/api/finance/transactions", Tx(h, itemId));

        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var json = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(itemId, json.GetProperty("data").GetProperty("planningItemId").GetGuid());
        var tx = await api.QueryAsync(db => db.FinanceTransactions.SingleAsync(t => t.HouseholdId == h.Id));
        Assert.Equal(itemId, tx.PlanningItemId);
    }

    [Fact]
    public async Task Fixed_item_linked_transaction_marks_it_paid_for_the_month_in_get_planning()
    {
        var h = await SetupAsync();
        var itemId = await CreateItemAsync(api, h, FixedBody(h));
        await api.ClientFor(h.User).PostAsJsonAsync("/api/finance/transactions", Tx(h, itemId));
        var txId = (await api.QueryAsync(db => db.FinanceTransactions.SingleAsync(t => t.HouseholdId == h.Id))).Id;

        var json = await api.ClientFor(h.User).GetFromJsonAsync<JsonElement>($"/api/planning?householdId={h.Id}&month=2026-06");
        var item = json.GetProperty("data").EnumerateArray().Single();
        Assert.True(item.GetProperty("paidThisMonth").GetBoolean());
        Assert.Equal(txId, item.GetProperty("paidTransactionId").GetGuid());
        Assert.False(item.GetProperty("paidViaCC").GetBoolean());

        var other = await api.ClientFor(h.User).GetFromJsonAsync<JsonElement>($"/api/planning?householdId={h.Id}&month=2026-07");
        Assert.False(other.GetProperty("data").EnumerateArray().Single().GetProperty("paidThisMonth").GetBoolean());
    }

    [Fact]
    public async Task Fixed_item_payment_does_not_change_installment_counter_nor_tasks()
    {
        var h = await SetupAsync();
        var itemId = await CreateItemAsync(api, h, FixedBody(h));

        await api.ClientFor(h.User).PostAsJsonAsync("/api/finance/transactions", Tx(h, itemId));

        var item = await api.QueryAsync(db => db.FinancePlanningItems.SingleAsync(i => i.Id == itemId));
        Assert.Equal(0, item.InstallmentsPaid);
        Assert.True(item.IsActive);
        Assert.Single(await TasksOfAsync(api, h.Id));
    }

    [Fact]
    public async Task Installment_item_payment_increments_paid_counter_and_deactivates_after_the_last_one()
    {
        var h = await SetupAsync();
        var itemId = await CreateItemAsync(api, h, InstallmentBody(h, total: 2));
        var client = api.ClientFor(h.User);

        await client.PostAsJsonAsync("/api/finance/transactions", Tx(h, itemId));
        var afterFirst = await api.QueryAsync(db => db.FinancePlanningItems.SingleAsync(i => i.Id == itemId));
        Assert.Equal(1, afterFirst.InstallmentsPaid);
        Assert.True(afterFirst.IsActive);

        await client.PostAsJsonAsync("/api/finance/transactions", Tx(h, itemId, "2026-07-15"));
        var afterSecond = await api.QueryAsync(db => db.FinancePlanningItems.SingleAsync(i => i.Id == itemId));
        Assert.Equal(2, afterSecond.InstallmentsPaid);
        Assert.False(afterSecond.IsActive);

        // BUG?: paying does not touch the generated tasks: both installment tasks stay active even when the
        // item is already fully paid and deactivated.
        var tasks = await TasksOfAsync(api, h.Id);
        Assert.Equal(2, tasks.Count);
        Assert.All(tasks, t => Assert.Equal("active", t.Status));
    }

    [Fact]
    public async Task Deleting_a_linked_transaction_reverts_the_installment_counter()
    {
        var h = await SetupAsync();
        var itemId = await CreateItemAsync(api, h, InstallmentBody(h, total: 3));
        var client = api.ClientFor(h.User);
        await client.PostAsJsonAsync("/api/finance/transactions", Tx(h, itemId));
        var txId = (await api.QueryAsync(db => db.FinanceTransactions.SingleAsync(t => t.HouseholdId == h.Id))).Id;

        var res = await client.DeleteAsync($"/api/finance/transactions/{txId}");

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var item = await api.QueryAsync(db => db.FinancePlanningItems.SingleAsync(i => i.Id == itemId));
        Assert.Equal(0, item.InstallmentsPaid);
    }

    [Fact]
    public async Task Create_transaction_with_unknown_planning_item_returns_not_found_and_persists_nothing()
    {
        var h = await SetupAsync();

        var res = await api.ClientFor(h.User).PostAsJsonAsync("/api/finance/transactions", Tx(h, Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Equal(0, await api.QueryAsync(db => db.FinanceTransactions.CountAsync(t => t.HouseholdId == h.Id)));
    }

    [Fact]
    public async Task Create_transaction_with_planning_item_of_another_household_returns_not_found()
    {
        var h = await SetupAsync();
        var other = await Seed.CreateHouseholdAsync(api);
        var foreignItemId = await CreateItemAsync(api, other, FixedBody(other));

        var res = await api.ClientFor(h.User).PostAsJsonAsync("/api/finance/transactions", Tx(h, foreignItemId));

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Equal(0, await api.QueryAsync(db => db.FinanceTransactions.CountAsync(t => t.HouseholdId == h.Id)));
    }

    [Fact]
    public async Task Item_paid_with_credit_card_is_flagged_paid_via_cc()
    {
        var h = await SetupAsync();
        var itemId = await CreateItemAsync(api, h, FixedBody(h));

        // Card closes on day 10 and the purchase is on day 15 -> refMonth 2026-07
        await api.ClientFor(h.User).PostAsJsonAsync("/api/finance/transactions", Tx(h, itemId, accountId: h.CardId));

        var json = await api.ClientFor(h.User).GetFromJsonAsync<JsonElement>($"/api/planning?householdId={h.Id}&month=2026-07");
        var item = json.GetProperty("data").EnumerateArray().Single();
        Assert.True(item.GetProperty("paidThisMonth").GetBoolean());
        Assert.True(item.GetProperty("paidViaCC").GetBoolean());
    }
}
