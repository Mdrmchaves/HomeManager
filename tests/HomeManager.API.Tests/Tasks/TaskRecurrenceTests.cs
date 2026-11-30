using System.Globalization;
using HomeManager.API.Tests.Infrastructure;
using HomeManager.API.Tests.Tasks.Support;
using Microsoft.EntityFrameworkCore;

namespace HomeManager.API.Tests.Tasks;

/// <summary>Recorrências: primeira ocorrência, geração lazy no GET por data, ausência de duplicatas e efeito de editar/desativar a série.</summary>
[Collection(ApiCollection.Name)]
public sealed class TaskRecurrenceTests(ApiFactory api)
{
    // DefaultNow = 2026-06-15 15:00Z = segunda-feira 15/06 em UTC-3.
    private static readonly DateOnly Today = new(2026, 6, 15);

    [Fact]
    public async Task Daily_series_repeated_get_of_today_does_not_duplicate_instance()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var first = await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Diária", recurrencePattern = "daily" });
        var rid = first.RecurrenceId!.Value;

        var list1 = await TaskHttp.ListAsync(client, h.Id, Today);
        var list2 = await TaskHttp.ListAsync(client, h.Id, Today);

        Assert.Single(list1, t => t.RecurrenceId == rid);
        Assert.Single(list2, t => t.RecurrenceId == rid);
        Assert.Equal(1, await TaskHttp.SeriesCountAsync(api, rid, Today));
    }

    [Fact]
    public async Task Lazy_generation_creates_instance_only_for_requested_day_and_is_idempotent()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var first = await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Diária", recurrencePattern = "daily" });
        var rid = first.RecurrenceId!.Value;
        Assert.Equal(1, await TaskHttp.SeriesTotalAsync(api, rid));

        var day = new DateOnly(2026, 6, 18);
        await TaskHttp.ListAsync(client, h.Id, day);
        var again = await TaskHttp.ListAsync(client, h.Id, day);

        Assert.Single(again, t => t.RecurrenceId == rid);
        Assert.Equal(1, await TaskHttp.SeriesCountAsync(api, rid, day));
        Assert.Equal(0, await TaskHttp.SeriesCountAsync(api, rid, new DateOnly(2026, 6, 16)));
        Assert.Equal(0, await TaskHttp.SeriesCountAsync(api, rid, new DateOnly(2026, 6, 17)));
        Assert.Equal(2, await TaskHttp.SeriesTotalAsync(api, rid)); // 15/06 (criação) + 18/06 (lazy)
    }

    [Fact]
    public async Task Get_of_past_date_does_not_generate_recurrence_instances()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var first = await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Diária", recurrencePattern = "daily" });
        var rid = first.RecurrenceId!.Value;

        var past = new DateOnly(2026, 6, 10);
        var list = await TaskHttp.ListAsync(client, h.Id, past);

        Assert.Empty(list);
        Assert.Equal(0, await TaskHttp.SeriesCountAsync(api, rid, past));
        Assert.Equal(1, await TaskHttp.SeriesTotalAsync(api, rid));
    }

    [Theory]
    [InlineData(1, "2026-06-21")] // Domingo: 21/06 é o próximo domingo
    [InlineData(2, "2026-06-15")] // Segunda: é hoje
    [InlineData(4, "2026-06-17")] // Quarta
    [InlineData(7, "2026-06-20")] // Sábado
    public async Task Weekly_first_occurrence_from_monday_15_06_follows_domingo_equals_1(int recurrenceDay, string expected)
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);

        var created = await TaskHttp.CreateAsync(client, new
        {
            householdId = h.Id, title = "Semanal", recurrencePattern = "weekly", recurrenceDay,
        });

        var expectedDate = DateOnly.Parse(expected, CultureInfo.InvariantCulture);
        Assert.Equal(TaskHttp.Noon(expectedDate), created.DueDate);
        Assert.Equal("weekly", created.RecurrencePattern);
        Assert.Equal(recurrenceDay, created.RecurrenceDay);
        Assert.Equal(1, await TaskHttp.SeriesCountAsync(api, created.RecurrenceId!.Value, expectedDate));
    }

    [Fact]
    public async Task Weekly_series_materializes_only_on_matching_weekday()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var first = await TaskHttp.CreateAsync(client, new
        {
            householdId = h.Id, title = "Quartas", recurrencePattern = "weekly", recurrenceDay = 4,
        });
        var rid = first.RecurrenceId!.Value;
        var wed17 = new DateOnly(2026, 6, 17);
        var wed24 = new DateOnly(2026, 6, 24);

        var tue16 = await TaskHttp.ListAsync(client, h.Id, new DateOnly(2026, 6, 16));
        Assert.DoesNotContain(tue16, t => t.RecurrenceId == rid);

        var listWed17 = await TaskHttp.ListAsync(client, h.Id, wed17);
        Assert.Single(listWed17, t => t.RecurrenceId == rid);

        var listWed24 = await TaskHttp.ListAsync(client, h.Id, wed24);
        Assert.Single(listWed24, t => t.RecurrenceId == rid);
        Assert.Equal(1, await TaskHttp.SeriesCountAsync(api, rid, wed24));
        Assert.Equal(2, await TaskHttp.SeriesTotalAsync(api, rid)); // 17/06 e 24/06 apenas
    }

    [Fact]
    public async Task Monthly_series_materializes_on_matching_day_of_month_without_duplicates()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var first = await TaskHttp.CreateAsync(client, new
        {
            householdId = h.Id, title = "Mensal", recurrencePattern = "monthly", recurrenceDay = 20,
        });
        var rid = first.RecurrenceId!.Value;
        Assert.Equal(TaskHttp.Noon(new DateOnly(2026, 6, 20)), first.DueDate);

        var jul19 = new DateOnly(2026, 7, 19);
        var jul20 = new DateOnly(2026, 7, 20);
        await TaskHttp.ListAsync(client, h.Id, jul19);
        Assert.Equal(0, await TaskHttp.SeriesCountAsync(api, rid, jul19));

        await TaskHttp.ListAsync(client, h.Id, jul20);
        var again = await TaskHttp.ListAsync(client, h.Id, jul20);
        Assert.Single(again, t => t.RecurrenceId == rid);
        Assert.Equal(1, await TaskHttp.SeriesCountAsync(api, rid, jul20));
    }

    // BUG?: EnsureRecurrenceInstancesAsync compara RecurrenceDay == dia do mês da data pedida, mas
    // FirstOccurrenceFrom "clampa" o dia 31 para o último dia do mês. Em meses com menos de 31 dias a série
    // nunca gera instância (ex.: 30/04), embora a primeira ocorrência tenha sido ajustada. Teste fixa o atual.
    [Fact]
    public async Task Monthly_day_31_is_clamped_on_creation_but_not_materialized_in_30_day_month()
    {
        await api.ResetAsync();
        api.Clock.SetUtcNow(new DateTimeOffset(2026, 2, 10, 15, 0, 0, TimeSpan.Zero));
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);

        var first = await TaskHttp.CreateAsync(client, new
        {
            householdId = h.Id, title = "Dia 31", recurrencePattern = "monthly", recurrenceDay = 31,
        });
        var rid = first.RecurrenceId!.Value;
        Assert.Equal(TaskHttp.Noon(new DateOnly(2026, 2, 28)), first.DueDate);

        await TaskHttp.ListAsync(client, h.Id, new DateOnly(2026, 3, 31));
        Assert.Equal(1, await TaskHttp.SeriesCountAsync(api, rid, new DateOnly(2026, 3, 31)));

        await TaskHttp.ListAsync(client, h.Id, new DateOnly(2026, 4, 30));
        Assert.Equal(0, await TaskHttp.SeriesCountAsync(api, rid, new DateOnly(2026, 4, 30)));
    }

    [Fact]
    public async Task Next_generated_instance_copies_title_from_latest_instance()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var first = await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Lixo", recurrencePattern = "daily" });
        await TaskHttp.UpdateAsync(client, first.Id, new { title = "Lixo da semana" });

        var list = await TaskHttp.ListAsync(client, h.Id, new DateOnly(2026, 6, 16));

        Assert.Equal("Lixo da semana", list.Single(t => t.RecurrenceId == first.RecurrenceId).Title);
    }

    [Fact]
    public async Task Updating_recurrence_assignee_affects_only_future_instances()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var member = await Seed.CreateUserAsync(api);
        await Seed.AddMemberAsync(api, h.Id, member);

        var first = await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Revezar", recurrencePattern = "daily" });
        var rid = first.RecurrenceId!.Value;
        var day16 = new DateOnly(2026, 6, 16);
        var before = (await TaskHttp.ListAsync(client, h.Id, day16)).Single(t => t.RecurrenceId == rid);
        Assert.Null(before.AssigneeId);

        var recurrence = await TaskHttp.UpdateRecurrenceAsync(client, rid, new { assigneeId = member.Id });
        Assert.Equal(member.Id, recurrence.AssigneeId);

        var day17 = await TaskHttp.ListAsync(client, h.Id, new DateOnly(2026, 6, 17));
        Assert.Equal(member.Id, day17.Single(t => t.RecurrenceId == rid).AssigneeId);

        var assignee16 = await api.QueryAsync(db => db.Tasks.Where(t => t.Id == before.Id).Select(t => t.AssigneeId).SingleAsync());
        Assert.Null(assignee16);
    }

    [Fact]
    public async Task Deactivating_recurrence_stops_future_instances_and_keeps_existing_ones()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var first = await TaskHttp.CreateAsync(client, new { householdId = h.Id, title = "Pausar", recurrencePattern = "daily" });
        var rid = first.RecurrenceId!.Value;
        var day16 = new DateOnly(2026, 6, 16);
        var day17 = new DateOnly(2026, 6, 17);
        await TaskHttp.ListAsync(client, h.Id, day16);

        var res = await client.DeleteAsync($"/api/task-recurrences/{rid}");

        Assert.Equal(System.Net.HttpStatusCode.NoContent, res.StatusCode);
        Assert.False(await TaskHttp.IsRecurrenceActiveAsync(api, rid));

        var list17 = await TaskHttp.ListAsync(client, h.Id, day17);
        Assert.DoesNotContain(list17, t => t.RecurrenceId == rid);
        Assert.Equal(0, await TaskHttp.SeriesCountAsync(api, rid, day17));
        Assert.Equal(1, await TaskHttp.SeriesCountAsync(api, rid, day16)); // instância já gerada permanece
    }
}
