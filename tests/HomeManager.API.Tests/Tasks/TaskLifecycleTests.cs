using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using HomeManager.API.Tests.Infrastructure;
using HomeManager.API.Tests.Tasks.Support;
using Microsoft.EntityFrameworkCore;

namespace HomeManager.API.Tests.Tasks;

/// <summary>Ciclo de vida de uma tarefa via HTTP: criação, edição, prazo, conclusão/reabertura, exclusão e fuso de "hoje".</summary>
[Collection(ApiCollection.Name)]
public sealed class TaskLifecycleTests(ApiFactory api)
{
    private static readonly DateOnly Today = new(2026, 6, 15); // DefaultNow em UTC-3

    [Fact]
    public async Task Create_simple_task_returns_201_active_and_due_date_normalized_to_noon_utc()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);

        var created = await TaskHttp.CreateAsync(client, new
        {
            householdId = h.Id, title = "Lavar louça", dueDate = "2026-06-20T08:30:00Z",
        });

        Assert.Equal("active", created.Status);
        Assert.Equal("Lavar louça", created.Title);
        Assert.Null(created.CompletedAt);
        Assert.Equal(TaskHttp.Noon(new DateOnly(2026, 6, 20)), created.DueDate);

        var stored = await api.QueryAsync(db => db.Tasks.SingleAsync(t => t.Id == created.Id));
        Assert.Equal(TaskHttp.Noon(new DateOnly(2026, 6, 20)), stored.DueDate);
    }

    [Fact]
    public async Task Create_task_without_due_date_stores_null_due_date()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);

        var created = await TaskHttp.CreateAsync(api.ClientFor(h.User), new { householdId = h.Id, title = "Sem prazo" });

        Assert.Null(created.DueDate);
        var stored = await api.QueryAsync(db => db.Tasks.SingleAsync(t => t.Id == created.Id));
        Assert.Null(stored.DueDate);
    }

    [Fact]
    public async Task Get_by_id_returns_the_created_task()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var created = await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Consultar" });

        var fetched = await TaskHttp.GetByIdAsync(client, created.Id);

        Assert.Equal(created.Id, fetched.Id);
        Assert.Equal("Consultar", fetched.Title);
    }

    [Fact]
    public async Task Update_title_keeps_existing_due_date()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var created = await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Antes", dueDate = "2026-06-20" });

        var updated = await TaskHttp.UpdateAsync(client, created.Id, new { title = "Depois" });

        Assert.Equal("Depois", updated.Title);
        Assert.Equal(TaskHttp.Noon(new DateOnly(2026, 6, 20)), updated.DueDate);
    }

    [Fact]
    public async Task Update_with_due_date_moves_it_and_normalizes_to_noon_utc()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var created = await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Mover", dueDate = "2026-06-20" });

        await TaskHttp.UpdateAsync(client, created.Id, new { dueDate = "2026-06-22T23:00:00Z" });

        var stored = await api.QueryAsync(db => db.Tasks.SingleAsync(t => t.Id == created.Id));
        Assert.Equal(TaskHttp.Noon(new DateOnly(2026, 6, 22)), stored.DueDate);
    }

    [Fact]
    public async Task Update_with_clear_due_date_removes_due_date_and_keeps_title()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var created = await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Limpar prazo", dueDate = "2026-06-20" });

        var updated = await TaskHttp.UpdateAsync(client, created.Id, new { clearDueDate = true });

        Assert.Null(updated.DueDate);
        Assert.Equal("Limpar prazo", updated.Title);
        var stored = await api.QueryAsync(db => db.Tasks.SingleAsync(t => t.Id == created.Id));
        Assert.Null(stored.DueDate);
    }

    [Fact]
    public async Task Complete_then_reopen_toggles_status_completed_at_and_completed_by()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var created = await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Alternar" });

        var completed = await TaskHttp.CompleteAsync(client, created.Id);
        Assert.Equal("completed", completed.Status);
        Assert.Equal(ApiFactory.DefaultNow.UtcDateTime, completed.CompletedAt);
        Assert.Equal(h.User.Id, completed.CompletedBy);

        var reopened = await TaskHttp.ReopenAsync(client, created.Id);
        Assert.Equal("active", reopened.Status);
        Assert.Null(reopened.CompletedAt);
        Assert.Null(reopened.CompletedBy);

        var stored = await api.QueryAsync(db => db.Tasks.SingleAsync(t => t.Id == created.Id));
        Assert.Equal("active", stored.Status);
        Assert.Null(stored.CompletedAt);
        Assert.Null(stored.CompletedBy);
    }

    [Fact]
    public async Task Complete_again_after_reopen_stamps_a_new_completed_at()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var created = await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Concluir de novo" });
        await TaskHttp.CompleteAsync(client, created.Id);
        await TaskHttp.ReopenAsync(client, created.Id);

        api.Clock.SetUtcNow(new DateTimeOffset(2026, 6, 15, 16, 30, 0, TimeSpan.Zero));
        var completedAgain = await TaskHttp.CompleteAsync(client, created.Id);

        Assert.Equal(new DateTime(2026, 6, 15, 16, 30, 0, DateTimeKind.Utc), completedAgain.CompletedAt);
    }

    [Fact]
    public async Task Delete_removes_task_and_later_get_returns_404()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var created = await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Excluir" });

        var res = await client.DeleteAsync($"/api/tasks/{created.Id}");

        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
        var get = await client.GetAsync($"/api/tasks/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.Equal(0, await api.QueryAsync(db => db.Tasks.CountAsync(t => t.Id == created.Id)));
    }

    // Fronteira de "hoje" (UTC-3 fixo, TodayInHouseholdTz): a tarefa ativa com prazo 15/06 só
    // aparece no GET de 15/06 enquanto o relógio estiver antes de 2026-06-16T03:00Z; a partir daí o dia já é 16/06.
    [Theory]
    [InlineData("2026-06-16T01:00:00Z", true)]   // 15/06 22:00 em UTC-3: ainda é hoje
    [InlineData("2026-06-16T02:59:59Z", true)]   // 15/06 23:59:59 em UTC-3
    [InlineData("2026-06-16T03:00:00Z", false)]  // 16/06 00:00 em UTC-3: 15/06 virou passado
    public async Task Listing_for_15_06_includes_active_task_only_while_household_today_is_15_06(string utcNow, bool expectedVisible)
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var created = await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Fronteira", dueDate = "2026-06-15" });

        api.Clock.SetUtcNow(DateTimeOffset.Parse(utcNow, CultureInfo.InvariantCulture));
        var list = await TaskHttp.ListAsync(client, h.Id, Today);

        Assert.Equal(expectedVisible, list.Any(t => t.Id == created.Id));
    }
}
