using System.Net;
using HomeManager.API.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static HomeManager.API.Tests.Planning.Support.PlanningTestSupport;

namespace HomeManager.API.Tests.Planning;

/// <summary>
/// Updating / deleting planning items and what happens to the generated tasks
/// (reconcile installments, rename future tasks, delete future tasks, preserve completed and past ones).
/// "Future" means due_date >= start of the UTC day of the clock.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class PlanningTaskMaintenanceTests(ApiFactory api)
{
    private const string Now = "2026-06-15T15:00:00Z";
    private const string Later = "2026-06-21T15:00:00Z"; // the 2026-06-20 task is now in the past

    private async Task<(IsolatedHousehold H, Guid ItemId, Guid RecId)> InstallmentSetupAsync(
        int total = 3, int paid = 0, int day = 20, string description = "Sofa")
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(Now));
        var h = await Seed.CreateHouseholdAsync(api);
        var itemId = await CreateItemAsync(api, h, InstallmentBody(h, description, day, total, paid));
        return (h, itemId, (await ItemRecurrenceIdAsync(api, itemId))!.Value);
    }

    private async Task<(IsolatedHousehold H, Guid ItemId, Guid RecId)> FixedSetupAsync(string description = "Aluguel", int day = 20)
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(Now));
        var h = await Seed.CreateHouseholdAsync(api);
        var itemId = await CreateItemAsync(api, h, FixedBody(h, description, day));
        return (h, itemId, (await ItemRecurrenceIdAsync(api, itemId))!.Value);
    }

    // ── Reconcile installments ────────────────────────────────────────────────

    [Theory]
    [InlineData(3, 5, 5)] // increase: the missing ones are created
    [InlineData(3, 2, 2)] // decrease: the surplus future ones are removed
    [InlineData(3, 1, 1)]
    [InlineData(3, 3, 3)] // unchanged: same number of tasks
    public async Task Update_installment_total_reconciles_task_count(int initialTotal, int newTotal, int expectedTasks)
    {
        var (h, itemId, recId) = await InstallmentSetupAsync(total: initialTotal);

        await UpdateItemAsync(api, h, itemId, UpdateBody("Sofa", "installment", 20, total: newTotal));

        var tasks = await TasksOfRecurrenceAsync(api, recId);
        Assert.Equal(expectedTasks, tasks.Count);
        Assert.Equal(
            Enumerable.Range(0, expectedTasks).Select(i => DueAt(2026, 6 + i, 20)).ToArray(),
            tasks.Select(t => t.DueDate!.Value).ToArray());
        Assert.All(tasks, t => Assert.Contains($"{newTotal}x", t.Description));
        Assert.Equal(recId, await ItemRecurrenceIdAsync(api, itemId)); // same anchor is reused
    }

    [Fact]
    public async Task Update_installment_paid_count_reduces_remaining_tasks()
    {
        var (h, itemId, recId) = await InstallmentSetupAsync(total: 4, paid: 0);

        await UpdateItemAsync(api, h, itemId, UpdateBody("Sofa", "installment", 20, total: 4, paid: 3));

        var task = Assert.Single(await TasksOfRecurrenceAsync(api, recId));
        Assert.Equal(DueAt(2026, 6, 20), task.DueDate);
    }

    [Fact]
    public async Task Update_installment_day_reschedules_all_future_tasks_and_updates_recurrence_day()
    {
        var (h, itemId, recId) = await InstallmentSetupAsync(total: 3, day: 20);

        await UpdateItemAsync(api, h, itemId, UpdateBody("Sofa", "installment", 25, total: 3));

        Assert.Equal(25, (await RecurrenceAsync(api, recId)).RecurrenceDay);
        var tasks = await TasksOfRecurrenceAsync(api, recId);
        Assert.Equal([DueAt(2026, 6, 25), DueAt(2026, 7, 25), DueAt(2026, 8, 25)], tasks.Select(t => t.DueDate!.Value).ToArray());
        Assert.All(tasks, t => Assert.Contains("vence dia 25", t.Description));
    }

    [Fact]
    public async Task Update_installment_total_preserves_completed_task_and_recreates_only_the_future_ones()
    {
        var (h, itemId, recId) = await InstallmentSetupAsync(total: 3);
        var first = (await TasksOfRecurrenceAsync(api, recId)).First();
        api.Clock.SetUtcNow(Utc(Later));
        await CompleteAsync(api, h, first.Id);

        await UpdateItemAsync(api, h, itemId, UpdateBody("Sofa", "installment", 20, total: 5));

        var tasks = await TasksOfRecurrenceAsync(api, recId);
        var completed = Assert.Single(tasks, t => t.Status == "completed");
        Assert.Equal(first.Id, completed.Id); // same row preserved
        Assert.Equal(DueAt(2026, 6, 20), completed.DueDate);
        var active = tasks.Where(t => t.Status == "active").ToList();
        Assert.Equal(
            [DueAt(2026, 7, 20), DueAt(2026, 8, 20), DueAt(2026, 9, 20), DueAt(2026, 10, 20), DueAt(2026, 11, 20)],
            active.Select(t => t.DueDate!.Value).ToArray());
        // BUG?: "remaining" is computed as total - installmentsPaid, and installmentsPaid only moves when a
        // transaction is linked (not when the task is completed). So completing a task and then editing the
        // item recreates `total` future tasks: 1 completed + 5 new = 6 tasks for a 5-installment item.
        Assert.Equal(6, tasks.Count);
    }

    [Fact]
    public async Task Update_installment_total_down_preserves_completed_task()
    {
        var (h, itemId, recId) = await InstallmentSetupAsync(total: 3);
        var first = (await TasksOfRecurrenceAsync(api, recId)).First();
        api.Clock.SetUtcNow(Utc(Later));
        await CompleteAsync(api, h, first.Id);

        await UpdateItemAsync(api, h, itemId, UpdateBody("Sofa", "installment", 20, total: 2));

        var tasks = await TasksOfRecurrenceAsync(api, recId);
        Assert.Equal(first.Id, tasks.Single(t => t.Status == "completed").Id);
        Assert.Equal([DueAt(2026, 7, 20), DueAt(2026, 8, 20)],
            tasks.Where(t => t.Status == "active").Select(t => t.DueDate!.Value).ToArray());
    }

    [Fact]
    public async Task Update_installment_preserves_overdue_active_task_with_its_old_title_and_retitles_new_ones()
    {
        var (h, itemId, recId) = await InstallmentSetupAsync(total: 3);
        api.Clock.SetUtcNow(Utc(Later)); // 06-20 task is overdue but still active

        await UpdateItemAsync(api, h, itemId, UpdateBody("Sofa Novo", "installment", 20, total: 3));

        var tasks = await TasksOfRecurrenceAsync(api, recId);
        var overdue = tasks.First();
        Assert.Equal(DueAt(2026, 6, 20), overdue.DueDate);
        Assert.Equal("Pagar: Sofa", overdue.Title);
        var future = tasks.Skip(1).ToList();
        Assert.Equal(3, future.Count);
        Assert.All(future, t => Assert.Equal("Pagar: Sofa Novo", t.Title));
    }

    [Fact]
    public async Task Update_installment_without_total_removes_future_tasks_and_creates_none()
    {
        var (h, itemId, recId) = await InstallmentSetupAsync(total: 3);

        // totalInstallments omitted: remaining = (null ?? 0) - 0 = 0 -> future tasks removed and none recreated.
        await UpdateItemAsync(api, h, itemId, UpdateBody("Sofa", "installment", 20, total: null));

        Assert.Empty(await TasksOfRecurrenceAsync(api, recId));
    }

    // ── Rename (fixed) ────────────────────────────────────────────────────────

    [Fact]
    public async Task Rename_fixed_item_retitles_only_future_active_tasks_and_keeps_completed_and_past_ones()
    {
        var (h, itemId, recId) = await FixedSetupAsync("Aluguel", 20);
        await GetTasksAsync(api, h, "2026-07-20"); // lazily generates the 07-20 instance
        var jun = (await TasksOfRecurrenceAsync(api, recId)).Single(t => t.DueDate == DueAt(2026, 6, 20));
        api.Clock.SetUtcNow(Utc(Later));
        await CompleteAsync(api, h, jun.Id);

        await UpdateItemAsync(api, h, itemId, UpdateBody("Aluguel Novo", "fixed", 20, amount: 300m));

        var tasks = await TasksOfRecurrenceAsync(api, recId);
        Assert.Equal(2, tasks.Count);
        var past = tasks.Single(t => t.DueDate == DueAt(2026, 6, 20));
        Assert.Equal("completed", past.Status);
        Assert.Equal("Pagar: Aluguel", past.Title);
        var future = tasks.Single(t => t.DueDate == DueAt(2026, 7, 20));
        Assert.Equal("Pagar: Aluguel Novo", future.Title);
        Assert.Contains("BRL — vence dia 20", future.Description);
    }

    [Fact]
    public async Task Rename_fixed_item_keeps_overdue_active_task_title()
    {
        var (h, itemId, recId) = await FixedSetupAsync("Aluguel", 20);
        api.Clock.SetUtcNow(Utc(Later));

        await UpdateItemAsync(api, h, itemId, UpdateBody("Aluguel Novo", "fixed", 20));

        var task = Assert.Single(await TasksOfRecurrenceAsync(api, recId));
        Assert.Equal("Pagar: Aluguel", task.Title); // due 06-20 < today 06-21
    }

    [Fact]
    public async Task Rename_fixed_item_updates_item_and_future_task_of_today()
    {
        var (h, itemId, recId) = await FixedSetupAsync("Aluguel", 15); // task due today (06-15)

        await UpdateItemAsync(api, h, itemId, UpdateBody("Aluguel Novo", "fixed", 15));

        var task = Assert.Single(await TasksOfRecurrenceAsync(api, recId));
        Assert.Equal("Pagar: Aluguel Novo", task.Title);
        var item = await api.QueryAsync(db => db.FinancePlanningItems.SingleAsync(i => i.Id == itemId));
        Assert.Equal("Aluguel Novo", item.Description);
    }

    [Fact]
    public async Task Update_fixed_day_changes_recurrence_day_but_does_not_move_existing_task()
    {
        var (h, itemId, recId) = await FixedSetupAsync("Aluguel", 20);

        await UpdateItemAsync(api, h, itemId, UpdateBody("Aluguel", "fixed", 25));

        Assert.Equal(25, (await RecurrenceAsync(api, recId)).RecurrenceDay);
        var task = Assert.Single(await TasksOfRecurrenceAsync(api, recId));
        // BUG?: the already generated task keeps due day 20 and its "vence dia 20" description after the day
        // changes to 25; only tasks generated lazily from now on use day 25.
        Assert.Equal(DueAt(2026, 6, 20), task.DueDate);
        Assert.Contains("vence dia 25", task.Description); // description is retitled, due date is not
    }

    // ── Deactivate / remove day / change type / add day ──────────────────────

    [Fact]
    public async Task Deactivate_fixed_item_deletes_future_tasks_and_deactivates_recurrence()
    {
        var (h, itemId, recId) = await FixedSetupAsync();

        await UpdateItemAsync(api, h, itemId, UpdateBody("Aluguel", "fixed", 20, isActive: false));

        Assert.Empty(await TasksOfRecurrenceAsync(api, recId));
        Assert.False((await RecurrenceAsync(api, recId)).IsActive);
        Assert.Equal(recId, await ItemRecurrenceIdAsync(api, itemId)); // day kept => link kept
    }

    [Fact]
    public async Task Reactivate_fixed_item_reactivates_recurrence_but_creates_no_task_and_lazy_task_gets_generic_title()
    {
        var (h, itemId, recId) = await FixedSetupAsync();
        await UpdateItemAsync(api, h, itemId, UpdateBody("Aluguel", "fixed", 20, isActive: false));

        await UpdateItemAsync(api, h, itemId, UpdateBody("Aluguel", "fixed", 20, isActive: true));

        Assert.True((await RecurrenceAsync(api, recId)).IsActive);
        Assert.Empty(await TasksOfRecurrenceAsync(api, recId));
        // BUG?: with every task of the series deleted, the lazy generator has no "last task" to copy the title
        // from and falls back to the generic "Tarefa recorrente" instead of "Pagar: Aluguel".
        var day = await GetTasksAsync(api, h, "2026-06-20");
        var t = Assert.Single(day);
        Assert.Equal("Tarefa recorrente", t.Title);
    }

    [Fact]
    public async Task Remove_day_from_fixed_item_deletes_future_tasks_and_unlinks_recurrence()
    {
        var (h, itemId, recId) = await FixedSetupAsync();

        await UpdateItemAsync(api, h, itemId, UpdateBody("Aluguel", "fixed", day: null));

        Assert.Empty(await TasksOfRecurrenceAsync(api, recId));
        Assert.False((await RecurrenceAsync(api, recId)).IsActive);
        Assert.Null(await ItemRecurrenceIdAsync(api, itemId));
    }

    [Fact]
    public async Task Add_day_to_item_without_recurrence_creates_recurrence_and_first_task()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(Utc(Now));
        var h = await Seed.CreateHouseholdAsync(api);
        var itemId = await CreateItemAsync(api, h, FixedBody(h, day: null));
        Assert.Empty(await TasksOfAsync(api, h.Id));

        await UpdateItemAsync(api, h, itemId, UpdateBody("Aluguel", "fixed", 20));

        var recId = (await ItemRecurrenceIdAsync(api, itemId))!.Value;
        Assert.True((await RecurrenceAsync(api, recId)).IsActive);
        var task = Assert.Single(await TasksOfRecurrenceAsync(api, recId));
        Assert.Equal(DueAt(2026, 6, 20), task.DueDate);
    }

    [Fact]
    public async Task Change_type_from_fixed_to_installment_replaces_recurrence_with_individual_tasks()
    {
        var (h, itemId, oldRecId) = await FixedSetupAsync();

        await UpdateItemAsync(api, h, itemId, UpdateBody("Aluguel", "installment", 20, total: 3));

        var newRecId = (await ItemRecurrenceIdAsync(api, itemId))!.Value;
        Assert.NotEqual(oldRecId, newRecId);
        Assert.False((await RecurrenceAsync(api, oldRecId)).IsActive);
        Assert.Empty(await TasksOfRecurrenceAsync(api, oldRecId));
        var rec = await RecurrenceAsync(api, newRecId);
        Assert.False(rec.IsActive); // installment anchors are inactive
        Assert.Equal(3, (await TasksOfRecurrenceAsync(api, newRecId)).Count);
    }

    [Fact]
    public async Task Change_type_from_installment_to_fixed_replaces_tasks_with_active_recurrence()
    {
        var (h, itemId, oldRecId) = await InstallmentSetupAsync(total: 3);

        await UpdateItemAsync(api, h, itemId, UpdateBody("Sofa", "fixed", 20));

        var newRecId = (await ItemRecurrenceIdAsync(api, itemId))!.Value;
        Assert.NotEqual(oldRecId, newRecId);
        Assert.Empty(await TasksOfRecurrenceAsync(api, oldRecId));
        Assert.True((await RecurrenceAsync(api, newRecId)).IsActive);
        Assert.Single(await TasksOfRecurrenceAsync(api, newRecId));
    }

    // ── Delete ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Delete_fixed_item_removes_future_tasks_keeps_completed_and_past_and_deactivates_recurrence()
    {
        var (h, itemId, recId) = await FixedSetupAsync("Aluguel", 20);
        await GetTasksAsync(api, h, "2026-07-20"); // 07-20 instance (future)
        var jun = (await TasksOfRecurrenceAsync(api, recId)).Single(t => t.DueDate == DueAt(2026, 6, 20));
        api.Clock.SetUtcNow(Utc(Later));
        await CompleteAsync(api, h, jun.Id);

        var res = await api.ClientFor(h.User).DeleteAsync($"/api/planning/{itemId}");

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var tasks = await TasksOfRecurrenceAsync(api, recId);
        var kept = Assert.Single(tasks);
        Assert.Equal(jun.Id, kept.Id);
        Assert.Equal("completed", kept.Status);
        Assert.False((await RecurrenceAsync(api, recId)).IsActive);
        Assert.Equal(0, await api.QueryAsync(db => db.FinancePlanningItems.CountAsync(i => i.Id == itemId)));
    }

    [Fact]
    public async Task Delete_installment_item_removes_future_tasks_and_keeps_overdue_and_completed_ones()
    {
        var (h, itemId, recId) = await InstallmentSetupAsync(total: 4, day: 20); // 06-20, 07-20, 08-20, 09-20
        var all = await TasksOfRecurrenceAsync(api, recId);
        // Pay (complete) the 06-20 one at 06-20, then move on to 07-21: 07-20 is overdue and active.
        api.Clock.SetUtcNow(Utc("2026-06-20T15:00:00Z"));
        await CompleteAsync(api, h, all[0].Id);
        api.Clock.SetUtcNow(Utc("2026-07-21T15:00:00Z"));

        var res = await api.ClientFor(h.User).DeleteAsync($"/api/planning/{itemId}");

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var tasks = await TasksOfRecurrenceAsync(api, recId);
        Assert.Equal(2, tasks.Count);
        Assert.Equal(["completed", "active"], tasks.Select(t => t.Status).ToArray());
        Assert.Equal([DueAt(2026, 6, 20), DueAt(2026, 7, 20)], tasks.Select(t => t.DueDate!.Value).ToArray());
        Assert.False((await RecurrenceAsync(api, recId)).IsActive);
        Assert.Equal(0, await api.QueryAsync(db => db.FinancePlanningItems.CountAsync(i => i.Id == itemId)));
    }

    [Fact]
    public async Task Delete_item_removes_future_tasks_from_get_tasks_view()
    {
        var (h, itemId, _) = await FixedSetupAsync("Aluguel", 20);
        Assert.Single(await GetTasksAsync(api, h, "2026-06-20"));

        await api.ClientFor(h.User).DeleteAsync($"/api/planning/{itemId}");

        Assert.Empty(await GetTasksAsync(api, h, "2026-06-20"));
        Assert.Empty(await GetTasksAsync(api, h, "2026-07-20"));
    }

    [Fact]
    public async Task Delete_unknown_item_returns_not_found()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);

        var res = await api.ClientFor(h.User).DeleteAsync($"/api/planning/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }
}
