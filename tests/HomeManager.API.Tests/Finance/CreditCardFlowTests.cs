using System.Net;
using System.Net.Http.Json;
using HomeManager.API.Models;
using HomeManager.API.Models.DTOs;
using HomeManager.API.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static HomeManager.API.Tests.FinanceFlows.FinanceFlowSupport;

namespace HomeManager.API.Tests.FinanceFlows;

/// <summary>Scenarios 3 and 4: refMonth on credit cards and installment purchases.</summary>
[Collection(ApiCollection.Name)]
public sealed class CreditCardFlowTests(ApiFactory api)
{
    [Theory]
    [InlineData("2026-03-10", "2026-03")] // closes on 10: day 10 still in this invoice
    [InlineData("2026-03-11", "2026-04")] // day 11 goes to next month's invoice
    [InlineData("2026-12-31", "2027-01")] // year rollover
    public async Task Card_closing_in_same_month_assigns_ref_month_by_close_day(string date, string expected)
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 1));
        var h = await Seed.CreateHouseholdAsync(api, cardCloseDay: 10);

        var tx = await CreateTxAsync(api.ClientFor(h.User), TxPayload(h.Id, h.CardId, 50m, date));

        Assert.Equal(expected, tx.RefMonth);
        var stored = await api.QueryAsync(db => db.FinanceTransactions.SingleAsync(t => t.Id == tx.Id));
        Assert.Equal(expected, stored.RefMonth);
    }

    [Theory]
    [InlineData("2026-04-18", "2026-04")]
    [InlineData("2026-05-01", "2026-04")] // on/before close day (2) of the following month: previous invoice
    [InlineData("2026-05-02", "2026-04")]
    [InlineData("2026-05-03", "2026-05")]
    [InlineData("2027-01-01", "2026-12")] // year rollback
    public async Task Card_closing_in_next_month_assigns_ref_month_by_close_day(string date, string expected)
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 1));
        var h = await Seed.CreateHouseholdAsync(api, cardCloseDay: 2, cardCloseMonthIsNext: true);

        var tx = await CreateTxAsync(api.ClientFor(h.User), TxPayload(h.Id, h.CardId, 50m, date));

        Assert.Equal(expected, tx.RefMonth);
    }

    [Fact]
    public async Task Non_card_account_ref_month_is_the_month_of_the_date()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);

        var tx = await CreateTxAsync(api.ClientFor(h.User), TxPayload(h.Id, h.AccountId, 50m, "2026-03-31"));

        Assert.Equal("2026-03", tx.RefMonth);
    }

    [Fact]
    public async Task Explicit_ref_month_overrides_the_billing_cycle()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api, cardCloseDay: 10);

        var tx = await CreateTxAsync(api.ClientFor(h.User), TxPayload(h.Id, h.CardId, 50m, "2026-03-20", refMonth: "2026-09"));

        Assert.Equal("2026-09", tx.RefMonth);
    }

    [Fact]
    public async Task Updating_date_recomputes_ref_month_but_amount_only_keeps_it()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api, cardCloseDay: 10);
        var client = api.ClientFor(h.User);
        var tx = await CreateTxAsync(client, TxPayload(h.Id, h.CardId, 50m, "2026-03-05"));
        Assert.Equal("2026-03", tx.RefMonth);

        await client.PutAsJsonAsync($"/api/finance/transactions/{tx.Id}", new { amount = 60m });
        Assert.Equal("2026-03", (await api.QueryAsync(db => db.FinanceTransactions.SingleAsync(t => t.Id == tx.Id))).RefMonth);

        await client.PutAsJsonAsync($"/api/finance/transactions/{tx.Id}", new { date = "2026-03-25" });
        Assert.Equal("2026-04", (await api.QueryAsync(db => db.FinanceTransactions.SingleAsync(t => t.Id == tx.Id))).RefMonth);

        await client.PutAsJsonAsync($"/api/finance/transactions/{tx.Id}", new { refMonth = "2026-12" });
        Assert.Equal("2026-12", (await api.QueryAsync(db => db.FinanceTransactions.SingleAsync(t => t.Id == tx.Id))).RefMonth);
    }

    [Fact]
    public async Task Accounts_list_reports_current_invoice_per_month_for_cards_only()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api, cardCloseDay: 10);
        var client = api.ClientFor(h.User);
        await CreateTxAsync(client, TxPayload(h.Id, h.CardId, 100m, "2026-03-05")); // -> 2026-03
        await CreateTxAsync(client, TxPayload(h.Id, h.CardId, 40m, "2026-03-20"));  // -> 2026-04
        await CreateTxAsync(client, TxPayload(h.Id, h.AccountId, 999m, "2026-03-05"));

        var res = await client.GetAsync($"/api/finance/accounts?householdId={h.Id}&month=2026-03");
        var accounts = (await res.Content.ReadFromJsonAsync<ApiResponse<List<AccountResponse>>>())!.Data!;

        Assert.Equal(100m, accounts.Single(a => a.Id == h.CardId).CurrentInvoice);
        Assert.Null(accounts.Single(a => a.Id == h.AccountId).CurrentInvoice);
    }

    [Fact]
    public async Task Creating_card_with_due_day_creates_one_payment_recurrence_and_task()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 20));
        var h = await Seed.CreateHouseholdAsync(api);

        var card = await CreateAccountAsync(api.ClientFor(h.User), h.Id, "Nubank", type: "cc", closeDay: 10, dueDay: 25, limit: 5000m);

        var stored = await api.QueryAsync(db => db.FinanceAccounts.SingleAsync(a => a.Id == card.Id));
        Assert.NotNull(stored.TaskRecurrenceId);
        var (recurrences, tasks) = await api.QueryAsync(async db => (
            await db.TaskRecurrences.CountAsync(r => r.Id == stored.TaskRecurrenceId),
            await db.Tasks.CountAsync(t => t.RecurrenceId == stored.TaskRecurrenceId)));
        Assert.Equal(1, recurrences);
        Assert.Equal(1, tasks);
    }

    [Fact]
    public async Task Creating_card_without_due_day_creates_no_recurrence()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);

        var card = await CreateAccountAsync(api.ClientFor(h.User), h.Id, "Sem vencimento", type: "cc", closeDay: 10);

        var stored = await api.QueryAsync(db => db.FinanceAccounts.SingleAsync(a => a.Id == card.Id));
        Assert.Null(stored.TaskRecurrenceId);
    }

    // ── Scenario 4: installment purchase ─────────────────────────────────────

    private async Task<PlanningItemResponse> CreateInstallmentItemAsync(HttpClient client, Guid householdId, int total, int paid = 0, int? dayOfMonth = 20)
    {
        var res = await client.PostAsJsonAsync("/api/planning", new
        {
            householdId,
            description = "Notebook",
            amount = 500m,
            currency = "BRL",
            category = "lf",
            type = "installment",
            dayOfMonth,
            totalInstallments = total,
            installmentsPaid = paid,
        });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<ApiResponse<PlanningItemResponse>>())!.Data!;
    }

    [Fact]
    public async Task Installment_purchase_creates_n_planning_tasks_and_card_payments_get_successive_ref_months()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 10));
        var h = await Seed.CreateHouseholdAsync(api, cardCloseDay: 10);
        var client = api.ClientFor(h.User);

        var item = await CreateInstallmentItemAsync(client, h.Id, total: 3);

        // Only the count is asserted here; task details belong to the Planning tests.
        var taskCount = await api.QueryAsync(db => db.Tasks.CountAsync(t => t.HouseholdId == h.Id));
        Assert.Equal(3, taskCount);

        var dates = new[] { "2026-03-20", "2026-04-20", "2026-05-20" };
        var expectedRef = new[] { "2026-04", "2026-05", "2026-06" }; // day 20 > close day 10 -> next month
        for (var i = 0; i < 3; i++)
        {
            var tx = await CreateTxAsync(client, TxPayload(h.Id, h.CardId, 500m, dates[i], planningItemId: item.Id, description: $"Notebook {i + 1}/3"));
            Assert.Equal(expectedRef[i], tx.RefMonth);
            Assert.Equal(item.Id, tx.PlanningItemId);
        }

        var stored = await api.QueryAsync(db => db.FinancePlanningItems.SingleAsync(p => p.Id == item.Id));
        Assert.Equal(3, stored.InstallmentsPaid);
        Assert.False(stored.IsActive); // all installments paid: item deactivated
    }

    [Fact]
    public async Task Deleting_an_installment_payment_decrements_paid_and_reactivates_the_item()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 10));
        var h = await Seed.CreateHouseholdAsync(api, cardCloseDay: 10);
        var client = api.ClientFor(h.User);
        var item = await CreateInstallmentItemAsync(client, h.Id, total: 2);
        var first = await CreateTxAsync(client, TxPayload(h.Id, h.CardId, 500m, "2026-03-20", planningItemId: item.Id));
        await CreateTxAsync(client, TxPayload(h.Id, h.CardId, 500m, "2026-04-20", planningItemId: item.Id));
        Assert.False((await api.QueryAsync(db => db.FinancePlanningItems.SingleAsync(p => p.Id == item.Id))).IsActive);

        await client.DeleteAsync($"/api/finance/transactions/{first.Id}");

        var stored = await api.QueryAsync(db => db.FinancePlanningItems.SingleAsync(p => p.Id == item.Id));
        Assert.Equal(1, stored.InstallmentsPaid);
        Assert.True(stored.IsActive);
    }

    [Fact]
    public async Task Installment_item_with_prior_payments_creates_only_remaining_tasks()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 10));
        var h = await Seed.CreateHouseholdAsync(api);

        await CreateInstallmentItemAsync(api.ClientFor(h.User), h.Id, total: 5, paid: 2);

        Assert.Equal(3, await api.QueryAsync(db => db.Tasks.CountAsync(t => t.HouseholdId == h.Id)));
    }

    [Fact]
    public async Task Linking_a_transaction_to_an_item_of_another_household_is_rejected()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(2026, 3, 10));
        var h = await Seed.CreateHouseholdAsync(api);
        var other = await Seed.CreateHouseholdAsync(api);
        var foreign = await CreateInstallmentItemAsync(api.ClientFor(other.User), other.Id, total: 2);

        var res = await api.ClientFor(h.User).PostAsJsonAsync("/api/finance/transactions",
            TxPayload(h.Id, h.CardId, 10m, "2026-03-20", planningItemId: foreign.Id));

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }
}
