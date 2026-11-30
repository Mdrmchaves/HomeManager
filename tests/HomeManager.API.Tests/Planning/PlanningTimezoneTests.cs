using HomeManager.API.Services.Finance;
using HomeManager.API.Tests.Infrastructure;
using static HomeManager.API.Tests.Planning.Support.PlanningTestSupport;

namespace HomeManager.API.Tests.Planning;

/// <summary>
/// Planning computes "today" in pure UTC while TaskService uses UTC-3 (household time). Between 00:00 and 03:00 UTC
/// the two disagree about which day it is. These tests pin down the current behaviour.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class PlanningTimezoneTests(ApiFactory api)
{
    [Fact]
    public async Task Fixed_item_created_at_15h_utc_uses_same_day_in_planning_and_tasks()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc("2026-06-15T15:00:00Z")); // 12:00 in the household: same calendar day
        var h = await Seed.CreateHouseholdAsync(api);

        await CreateItemAsync(api, h, FixedBody(h, "Agua", day: 15));

        Assert.Equal(DueAt(2026, 6, 15), Assert.Single(await TasksOfAsync(api, h.Id)).DueDate);
        var today = await GetTasksAsync(api, h, "2026-06-15");
        Assert.Equal("Pagar: Agua", Assert.Single(today).Title);
    }

    [Fact]
    public async Task Fixed_item_due_on_household_today_stores_next_month_task_when_utc_is_already_tomorrow()
    {
        await api.ResetAsync();
        // 02:00Z on 06-16 = 23:00 on 06-15 in the household (UTC-3): household "today" is 2026-06-15.
        api.Clock.SetUtcNow(Utc("2026-06-16T02:00:00Z"));
        var h = await Seed.CreateHouseholdAsync(api);

        await CreateItemAsync(api, h, FixedBody(h, "Agua", day: 15));

        // BUG?: Planning takes "today" = 2026-06-16 (UTC), so a bill due on day 15, which is still TODAY for the
        // household, gets its first stored task on 2026-07-15 instead of 2026-06-15.
        var task = Assert.Single(await TasksOfAsync(api, h.Id));
        Assert.Equal(DueAt(2026, 7, 15), task.DueDate);

        // The active recurrence compensates: GET /api/tasks for the household's today lazily generates the
        // 06-15 instance, so the user still sees it today (and the DB now holds both).
        var today = await GetTasksAsync(api, h, "2026-06-15");
        Assert.Equal(DueAt(2026, 6, 15), Assert.Single(today).Due);
        Assert.Equal(2, (await TasksOfAsync(api, h.Id)).Count);
    }

    [Fact]
    public async Task Fixed_item_due_on_utc_today_appears_as_tomorrow_for_the_household()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc("2026-06-16T02:00:00Z")); // household today = 06-15
        var h = await Seed.CreateHouseholdAsync(api);

        await CreateItemAsync(api, h, FixedBody(h, "Agua", day: 16));

        // Planning places the task on 06-16 (its "today"); the household sees it as tomorrow, not today.
        Assert.Equal(DueAt(2026, 6, 16), Assert.Single(await TasksOfAsync(api, h.Id)).DueDate);
        Assert.Empty(await GetTasksAsync(api, h, "2026-06-15"));
        Assert.Equal("Pagar: Agua", Assert.Single(await GetTasksAsync(api, h, "2026-06-16")).Title);
    }

    [Fact]
    public async Task Installment_series_created_after_21h_local_skips_the_installment_due_on_household_today()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc("2026-06-16T02:00:00Z"));
        var h = await Seed.CreateHouseholdAsync(api);

        await CreateItemAsync(api, h, InstallmentBody(h, "Sofa", day: 15, total: 2));

        // BUG?: same UTC vs UTC-3 divergence: the first installment, due on the household's today (06-15),
        // is scheduled for 07-15; the series therefore ends in 08-15 instead of 07-15.
        var dates = (await TasksOfAsync(api, h.Id)).Select(t => t.DueDate!.Value).ToArray();
        Assert.Equal([DueAt(2026, 7, 15), DueAt(2026, 8, 15)], dates);
        Assert.Empty(await GetTasksAsync(api, h, "2026-06-15")); // inactive anchor => no lazy compensation
    }

    [Theory]
    [InlineData(2026, 6, 15, 15, 2026, 6, 15)]
    [InlineData(2026, 6, 15, 10, 2026, 7, 10)]
    [InlineData(2026, 1, 31, 31, 2026, 1, 31)]
    [InlineData(2026, 2, 1, 31, 2026, 2, 28)]
    [InlineData(2026, 12, 31, 1, 2027, 1, 1)]
    [InlineData(2028, 2, 1, 31, 2028, 2, 29)] // leap year
    public void NextOccurrenceFrom_returns_first_matching_day_on_or_after_the_given_date(
        int y, int m, int d, int day, int ey, int em, int ed)
    {
        Assert.Equal(new DateOnly(ey, em, ed), PlanningService.NextOccurrenceFrom(new DateOnly(y, m, d), day));
    }
}
