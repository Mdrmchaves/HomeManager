using HomeManager.API.Tests.Infrastructure;
using HomeManager.API.Tests.Tasks.Support;

namespace HomeManager.API.Tests.Tasks;

/// <summary>Ordenação da listagem por data (rank: vencidas → do dia → sem prazo → concluídas hoje) e listagem de dias passados.</summary>
[Collection(ApiCollection.Name)]
public sealed class TaskOrderingTests(ApiFactory api)
{
    // DefaultNow = 15/06/2026 (UTC-3).
    private static readonly DateOnly Today = new(2026, 6, 15);

    [Fact]
    public async Task Today_list_orders_overdue_then_due_today_then_no_due_then_completed_today()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);

        // Concluída ontem: não deve aparecer na lista de hoje.
        api.Clock.SetUtcNow(new DateTimeOffset(2026, 6, 14, 12, 0, 0, TimeSpan.Zero));
        var ontem = await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Concluída ontem" });
        await TaskHttp.CompleteAsync(client, ontem.Id);
        api.Clock.SetUtcNow(ApiFactory.DefaultNow);

        // Criadas em ordem diferente da esperada.
        await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Atrasada 12/06", dueDate = "2026-06-12" });
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Hoje", dueDate = "2026-06-15" });
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Sem prazo" });
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Futura", dueDate = "2026-06-20" });
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Atrasada 10/06", dueDate = "2026-06-10" });
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var concluidaHoje = await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Concluida hoje" });
        await TaskHttp.CompleteAsync(client, concluidaHoje.Id);

        var list = await TaskHttp.ListAsync(client, h.Id, Today);

        List<string> expected = ["Atrasada 10/06", "Atrasada 12/06", "Hoje", "Sem prazo", "Concluida hoje"];
        Assert.Equal(expected, list.Select(t => t.Title).ToList());
    }

    [Fact]
    public async Task Today_list_orders_tasks_without_due_date_by_creation_time()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);

        await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Primeira" });
        api.Clock.Advance(TimeSpan.FromMinutes(5));
        await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Segunda" });

        var list = await TaskHttp.ListAsync(client, h.Id, Today);

        List<string> expected = ["Primeira", "Segunda"];
        Assert.Equal(expected, list.Select(t => t.Title).ToList());
    }

    [Fact]
    public async Task Past_date_lists_only_tasks_completed_that_day_ordered_by_completed_at()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var a = await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "A" });
        var b = await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "B" });
        await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Ativa atrasada", dueDate = "2026-06-10" });

        api.Clock.SetUtcNow(new DateTimeOffset(2026, 6, 10, 11, 0, 0, TimeSpan.Zero));
        await TaskHttp.CompleteAsync(client, a.Id);
        api.Clock.SetUtcNow(new DateTimeOffset(2026, 6, 10, 9, 0, 0, TimeSpan.Zero));
        await TaskHttp.CompleteAsync(client, b.Id);
        api.Clock.SetUtcNow(ApiFactory.DefaultNow);

        var list = await TaskHttp.ListAsync(client, h.Id, new DateOnly(2026, 6, 10));

        List<string> expected = ["B", "A"]; // 09:00 antes de 11:00; a ativa atrasada não aparece
        Assert.Equal(expected, list.Select(t => t.Title).ToList());
    }

    // BUG?: a listagem de "concluídas hoje" filtra CompletedAt por dia UTC ([00:00Z, 24:00Z)), enquanto "hoje"
    // é UTC-3. Uma tarefa concluída em 16/06 01:00Z (15/06 22:00 local) não aparece na lista de 15/06, nem como
    // concluída nem como ativa. Teste fixa o comportamento atual.
    [Fact]
    public async Task Task_completed_after_utc_midnight_is_not_listed_for_household_today_BUG()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var created = await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Noturna" });

        api.Clock.SetUtcNow(new DateTimeOffset(2026, 6, 16, 1, 0, 0, TimeSpan.Zero));
        await TaskHttp.CompleteAsync(client, created.Id);

        var list = await TaskHttp.ListAsync(client, h.Id, Today);

        Assert.DoesNotContain(list, t => t.Id == created.Id);
    }
}
