using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeManager.API.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static HomeManager.API.Tests.Planning.Support.PlanningTestSupport;

namespace HomeManager.API.Tests.Planning;

/// <summary>Credit card with a due day creates a monthly "Pagar fatura" recurrence (FinanceService.CreateCcPaymentRecurrenceAsync).</summary>
[Collection(ApiCollection.Name)]
public sealed class CreditCardPaymentRecurrenceTests(ApiFactory api)
{
    private async Task<IsolatedHousehold> SetupAsync(string now = "2026-06-15T15:00:00Z")
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(now));
        return await Seed.CreateHouseholdAsync(api);
    }

    private async Task<Guid> CreateAccountAsync(IsolatedHousehold h, string name, string type, int? dueDay)
    {
        var res = await api.ClientFor(h.User).PostAsJsonAsync("/api/finance/accounts", new
        {
            householdId = h.Id, name, currency = "BRL", type, closeDay = 5, closeMonthIsNext = false,
            dueDay, limit = 1000m, balance = 0m,
        });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("id").GetGuid();
    }

    private async Task PutAccountAsync(Guid id, IsolatedHousehold h, object body)
    {
        var res = await api.ClientFor(h.User).PutAsJsonAsync($"/api/finance/accounts/{id}", body);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    private Task<Guid?> AccountRecurrenceAsync(Guid accountId) =>
        api.QueryAsync(async db => (await db.FinanceAccounts.SingleAsync(a => a.Id == accountId)).TaskRecurrenceId);

    [Fact]
    public async Task Create_cc_with_due_day_creates_active_monthly_recurrence_and_first_task()
    {
        var h = await SetupAsync();

        var accId = await CreateAccountAsync(h, "Visa", "cc", dueDay: 12);

        var recId = (await AccountRecurrenceAsync(accId))!.Value;
        var rec = await RecurrenceAsync(api, recId);
        Assert.Equal("monthly", rec.Pattern);
        Assert.Equal(12, rec.RecurrenceDay);
        Assert.True(rec.IsActive);
        var task = Assert.Single(await TasksOfRecurrenceAsync(api, recId));
        Assert.Equal("Pagar fatura: Visa", task.Title);
        Assert.Equal("Vencimento dia 12", task.Description);
        Assert.Equal(DueAt(2026, 7, 12), task.DueDate); // 12 < 15 -> next month
        Assert.Equal("active", task.Status);
    }

    [Theory]
    [InlineData("2026-06-15T15:00:00Z", 20, "2026-06-20")]
    [InlineData("2026-06-15T15:00:00Z", 15, "2026-06-15")]
    [InlineData("2026-06-15T15:00:00Z", 31, "2026-06-30")]
    public async Task Create_cc_first_task_date_follows_next_monthly_occurrence(string now, int dueDay, string expected)
    {
        var h = await SetupAsync(now);

        var accId = await CreateAccountAsync(h, "Visa", "cc", dueDay);

        var task = Assert.Single(await TasksOfRecurrenceAsync(api, (await AccountRecurrenceAsync(accId))!.Value));
        var d = DateOnly.Parse(expected);
        Assert.Equal(DueAt(d.Year, d.Month, d.Day), task.DueDate);
    }

    [Fact]
    public async Task Create_cc_task_is_visible_through_get_tasks_on_its_due_day()
    {
        var h = await SetupAsync();
        await CreateAccountAsync(h, "Visa", "cc", dueDay: 20);

        var day = await GetTasksAsync(api, h, "2026-06-20");

        Assert.Equal("Pagar fatura: Visa", Assert.Single(day).Title);
    }

    [Theory]
    [InlineData("cc", null)]      // card without due day
    [InlineData("account", 12)]   // regular account never gets a recurrence
    public async Task Create_account_without_cc_due_day_creates_no_recurrence(string type, int? dueDay)
    {
        var h = await SetupAsync();

        var accId = await CreateAccountAsync(h, "Conta", type, dueDay);

        Assert.Null(await AccountRecurrenceAsync(accId));
        Assert.Empty(await TasksOfAsync(api, h.Id));
    }

    [Fact]
    public async Task Rename_cc_retitles_only_future_active_tasks()
    {
        var h = await SetupAsync();
        var accId = await CreateAccountAsync(h, "Visa", "cc", dueDay: 20);
        var recId = (await AccountRecurrenceAsync(accId))!.Value;
        await GetTasksAsync(api, h, "2026-07-20"); // lazily generates the 07-20 instance
        var jun = (await TasksOfRecurrenceAsync(api, recId)).Single(t => t.DueDate == DueAt(2026, 6, 20));
        api.Clock.SetUtcNow(Utc("2026-06-21T15:00:00Z"));
        await CompleteAsync(api, h, jun.Id);

        await PutAccountAsync(accId, h, new { name = "Visa Gold" });

        var tasks = await TasksOfRecurrenceAsync(api, recId);
        Assert.Equal("Pagar fatura: Visa", tasks.Single(t => t.DueDate == DueAt(2026, 6, 20)).Title);
        Assert.Equal("Pagar fatura: Visa Gold", tasks.Single(t => t.DueDate == DueAt(2026, 7, 20)).Title);
    }

    [Fact]
    public async Task Change_cc_due_day_updates_recurrence_day_but_not_existing_tasks()
    {
        var h = await SetupAsync();
        var accId = await CreateAccountAsync(h, "Visa", "cc", dueDay: 20);
        var recId = (await AccountRecurrenceAsync(accId))!.Value;

        await PutAccountAsync(accId, h, new { dueDay = 25 });

        Assert.Equal(25, (await RecurrenceAsync(api, recId)).RecurrenceDay);
        var task = Assert.Single(await TasksOfRecurrenceAsync(api, recId));
        // BUG?: the already generated task keeps due day 20 and "Vencimento dia 20" after the card's due day changes.
        Assert.Equal(DueAt(2026, 6, 20), task.DueDate);
        Assert.Equal("Vencimento dia 20", task.Description);
    }

    [Fact]
    public async Task Deactivate_and_reactivate_cc_toggles_recurrence_without_deleting_tasks()
    {
        var h = await SetupAsync();
        var accId = await CreateAccountAsync(h, "Visa", "cc", dueDay: 20);
        var recId = (await AccountRecurrenceAsync(accId))!.Value;

        await PutAccountAsync(accId, h, new { isActive = false });
        Assert.False((await RecurrenceAsync(api, recId)).IsActive);
        Assert.Single(await TasksOfRecurrenceAsync(api, recId)); // tasks are kept

        await PutAccountAsync(accId, h, new { isActive = true });
        Assert.True((await RecurrenceAsync(api, recId)).IsActive);
    }

    [Fact]
    public async Task Add_due_day_to_cc_without_one_creates_the_recurrence()
    {
        var h = await SetupAsync();
        var accId = await CreateAccountAsync(h, "Visa", "cc", dueDay: null);
        Assert.Null(await AccountRecurrenceAsync(accId));

        await PutAccountAsync(accId, h, new { dueDay = 20 });

        var recId = (await AccountRecurrenceAsync(accId))!.Value;
        Assert.True((await RecurrenceAsync(api, recId)).IsActive);
        Assert.Equal(DueAt(2026, 6, 20), Assert.Single(await TasksOfRecurrenceAsync(api, recId)).DueDate);
    }

    [Fact]
    public async Task Change_cc_to_regular_account_deactivates_and_unlinks_recurrence()
    {
        var h = await SetupAsync();
        var accId = await CreateAccountAsync(h, "Visa", "cc", dueDay: 20);
        var recId = (await AccountRecurrenceAsync(accId))!.Value;

        await PutAccountAsync(accId, h, new { type = "account" });

        Assert.Null(await AccountRecurrenceAsync(accId));
        Assert.False((await RecurrenceAsync(api, recId)).IsActive);
    }
}
