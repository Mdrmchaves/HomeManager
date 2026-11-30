using System.Net;
using System.Net.Http.Json;
using HomeManager.API.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static HomeManager.API.Tests.Planning.Support.PlanningTestSupport;

namespace HomeManager.API.Tests.Planning;

/// <summary>Creating planning items: fixed payments generate a monthly recurrence; installments generate N individual tasks.</summary>
[Collection(ApiCollection.Name)]
public sealed class PlanningTaskGenerationTests(ApiFactory api)
{
    // ── Fixed payment → monthly recurrence ────────────────────────────────────

    [Fact]
    public async Task Create_fixed_item_with_day_creates_active_monthly_recurrence_and_first_task()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc("2026-06-15T15:00:00Z"));
        var h = await Seed.CreateHouseholdAsync(api);

        var itemId = await CreateItemAsync(api, h, FixedBody(h, "Aluguel", day: 20, amount: 200m));

        var recId = await ItemRecurrenceIdAsync(api, itemId);
        Assert.NotNull(recId);
        var rec = await RecurrenceAsync(api, recId!.Value);
        Assert.Equal("monthly", rec.Pattern);
        Assert.Equal(20, rec.RecurrenceDay);
        Assert.True(rec.IsActive);
        Assert.Equal(h.Id, rec.HouseholdId);
        Assert.Equal(h.User.Id, rec.CreatedBy);

        var tasks = await TasksOfAsync(api, h.Id);
        var task = Assert.Single(tasks);
        Assert.Equal(recId, task.RecurrenceId);
        Assert.Equal("Pagar: Aluguel", task.Title);
        Assert.Contains("BRL — vence dia 20", task.Description);
        Assert.Equal(DueAt(2026, 6, 20), task.DueDate);
        Assert.Equal("active", task.Status);
        Assert.Equal(h.User.Id, task.CreatedBy);
    }

    [Theory]
    [InlineData("2026-06-15T15:00:00Z", 20, "2026-06-20")] // later this month
    [InlineData("2026-06-15T15:00:00Z", 15, "2026-06-15")] // today counts
    [InlineData("2026-06-15T15:00:00Z", 10, "2026-07-10")] // already passed -> next month
    [InlineData("2026-06-15T15:00:00Z", 31, "2026-06-30")] // clamped to the month length
    [InlineData("2026-02-10T15:00:00Z", 31, "2026-02-28")] // clamped in February
    [InlineData("2026-12-20T15:00:00Z", 5, "2027-01-05")]  // year rollover
    public async Task Create_fixed_item_first_task_follows_next_occurrence_rule(string now, int day, string expectedDate)
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(now));
        var h = await Seed.CreateHouseholdAsync(api);

        await CreateItemAsync(api, h, FixedBody(h, day: day));

        var task = Assert.Single(await TasksOfAsync(api, h.Id));
        var expected = DateOnly.Parse(expectedDate);
        Assert.Equal(DueAt(expected.Year, expected.Month, expected.Day), task.DueDate);
    }

    [Fact]
    public async Task Create_fixed_item_without_day_creates_no_recurrence_and_no_tasks()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);

        var itemId = await CreateItemAsync(api, h, FixedBody(h, day: null));

        Assert.Null(await ItemRecurrenceIdAsync(api, itemId));
        Assert.Empty(await TasksOfAsync(api, h.Id));
        Assert.Equal(0, await api.QueryAsync(db => db.TaskRecurrences.CountAsync(r => r.HouseholdId == h.Id)));
    }

    [Fact]
    public async Task Fixed_recurrence_generates_next_month_task_lazily_on_get_with_the_same_title()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc("2026-06-15T15:00:00Z"));
        var h = await Seed.CreateHouseholdAsync(api);
        await CreateItemAsync(api, h, FixedBody(h, "Internet", day: 20));

        Assert.Single(await TasksOfAsync(api, h.Id));
        var day = await GetTasksAsync(api, h, "2026-07-20");

        var t = Assert.Single(day);
        Assert.Equal("Pagar: Internet", t.Title);
        Assert.Equal(DueAt(2026, 7, 20), t.Due);
        Assert.Equal(2, (await TasksOfAsync(api, h.Id)).Count);
    }

    [Fact]
    public async Task Created_task_is_visible_through_get_tasks_on_its_due_day()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc("2026-06-15T15:00:00Z"));
        var h = await Seed.CreateHouseholdAsync(api);
        await CreateItemAsync(api, h, FixedBody(h, "Luz", day: 20));

        var day = await GetTasksAsync(api, h, "2026-06-20");

        var t = Assert.Single(day);
        Assert.Equal("Pagar: Luz", t.Title);
        Assert.Equal("active", t.Status);
        Assert.Empty(await GetTasksAsync(api, h, "2026-06-19"));
    }

    [Fact]
    public async Task Create_installment_item_without_total_falls_back_to_fixed_recurrence()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);

        var itemId = await CreateItemAsync(api, h, InstallmentBody(h, total: null));

        // BUG?: type "installment" without totalInstallments silently creates an ACTIVE monthly (fixed-style)
        // recurrence, i.e. an endless series, instead of being rejected.
        var rec = await RecurrenceAsync(api, (await ItemRecurrenceIdAsync(api, itemId))!.Value);
        Assert.True(rec.IsActive);
        Assert.Single(await TasksOfAsync(api, h.Id));
    }

    // ── Installments → N individual tasks ─────────────────────────────────────

    [Fact]
    public async Task Create_installment_item_creates_inactive_anchor_and_one_task_per_remaining_installment()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc("2026-06-15T15:00:00Z"));
        var h = await Seed.CreateHouseholdAsync(api);

        var itemId = await CreateItemAsync(api, h, InstallmentBody(h, "Sofa", day: 20, total: 4, paid: 1));

        var recId = (await ItemRecurrenceIdAsync(api, itemId))!.Value;
        var rec = await RecurrenceAsync(api, recId);
        Assert.False(rec.IsActive); // anchor only: no lazy generation
        Assert.Equal("monthly", rec.Pattern);
        Assert.Equal(20, rec.RecurrenceDay);

        var tasks = await TasksOfRecurrenceAsync(api, recId);
        Assert.Equal(3, tasks.Count);
        Assert.Equal(
            [DueAt(2026, 6, 20), DueAt(2026, 7, 20), DueAt(2026, 8, 20)],
            tasks.Select(t => t.DueDate!.Value).ToArray());
        Assert.All(tasks, t =>
        {
            Assert.Equal("Pagar: Sofa", t.Title);
            Assert.Contains("4x — vence dia 20", t.Description);
            Assert.Equal("active", t.Status);
        });
    }

    [Theory]
    [InlineData(1, 0, 1)]
    [InlineData(12, 0, 12)]
    [InlineData(12, 5, 7)]
    [InlineData(3, 3, 0)] // fully paid: anchor only, no tasks
    public async Task Create_installment_item_task_count_is_total_minus_paid(int total, int paid, int expectedTasks)
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc("2026-06-15T15:00:00Z"));
        var h = await Seed.CreateHouseholdAsync(api);

        await CreateItemAsync(api, h, InstallmentBody(h, total: total, paid: paid));

        Assert.Equal(expectedTasks, (await TasksOfAsync(api, h.Id)).Count);
    }

    [Fact]
    public async Task Installment_series_does_not_generate_extra_tasks_lazily()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc("2026-06-15T15:00:00Z"));
        var h = await Seed.CreateHouseholdAsync(api);
        await CreateItemAsync(api, h, InstallmentBody(h, total: 2, day: 20));

        Assert.Empty(await GetTasksAsync(api, h, "2026-09-20")); // inactive anchor => nothing generated
        Assert.Equal(2, (await TasksOfAsync(api, h.Id)).Count);
    }

    [Fact]
    public async Task Create_installment_item_on_day_31_clamps_each_month_without_drifting()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc("2026-01-10T15:00:00Z"));
        var h = await Seed.CreateHouseholdAsync(api);

        await CreateItemAsync(api, h, InstallmentBody(h, day: 31, total: 4));

        var dates = (await TasksOfAsync(api, h.Id)).Select(t => DateOnly.FromDateTime(t.DueDate!.Value)).ToArray();
        Assert.Equal(
            [new DateOnly(2026, 1, 31), new DateOnly(2026, 2, 28), new DateOnly(2026, 3, 31), new DateOnly(2026, 4, 30)],
            dates);
    }

    [Fact]
    public async Task Create_item_with_day_zero_is_rejected_by_a_caught_exception_and_persists_nothing()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);

        var res = await api.ClientFor(h.User).PostAsJsonAsync("/api/planning", FixedBody(h, day: 0));

        // BUG?: there is no validator for planning requests (the [Range] attributes are not enforced); day 0 only
        // fails because DateOnly construction throws inside the service, which the catch turns into a 400.
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Empty(await TasksOfAsync(api, h.Id));
    }

    [Fact]
    public async Task Create_item_with_day_32_is_accepted_and_clamped_to_month_end()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc("2026-06-15T15:00:00Z"));
        var h = await Seed.CreateHouseholdAsync(api);

        var res = await api.ClientFor(h.User).PostAsJsonAsync("/api/planning", FixedBody(h, day: 32));

        // BUG?: dayOfMonth 32 violates [Range(1, 31)] but is accepted (no validator); it is clamped to the month length.
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        Assert.Equal(DueAt(2026, 6, 30), Assert.Single(await TasksOfAsync(api, h.Id)).DueDate);
    }

    [Fact]
    public async Task Create_item_with_zero_amount_is_accepted()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);

        var res = await api.ClientFor(h.User).PostAsJsonAsync("/api/planning", FixedBody(h, amount: 0m));

        // BUG?: amount 0 violates [Range(0.01, ...)] but is accepted (no FluentValidation validator for planning).
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
    }
}
