using System.Globalization;
using HomeManager.API.Services.Tasks;
using TaskEntity = HomeManager.API.Models.Tasks.Task;

namespace HomeManager.API.Tests.Unit;

/// <summary>Ranking de ordenacao do GET de tarefas do dia: TaskService.Rank.
/// Ordem: vencidas (0) -> do dia ou futuras (1) -> sem prazo (2) -> concluidas (3).
/// Sem banco, sem ApiFactory.</summary>
public sealed class TaskRankTests
{
    // Inicio do "hoje" em Porto Alegre (UTC-3) = 2026-06-15 03:00Z.
    private static readonly DateTime TodayStart = new(2026, 6, 15, 3, 0, 0, DateTimeKind.Utc);

    private static TaskEntity Task(string status, string? dueUtc) => new()
    {
        Id = Guid.NewGuid(),
        Title = "t",
        Status = status,
        DueDate = dueUtc is null ? null : DateTime.SpecifyKind(DateTime.Parse(dueUtc, CultureInfo.InvariantCulture), DateTimeKind.Utc),
        CreatedBy = Guid.NewGuid(),
    };

    [Theory]
    [InlineData("active", "2026-06-14T12:00:00", 0)] // ontem ao meio-dia: vencida
    [InlineData("active", "2026-06-14T23:59:59", 0)] // um segundo antes do hoje: ainda vencida
    [InlineData("active", "2025-01-01T12:00:00", 0)] // muito atrasada
    [InlineData("active", "2026-06-15T03:00:00", 1)] // exatamente no inicio do hoje: do dia, nao vencida
    [InlineData("active", "2026-06-15T12:00:00", 1)] // do dia (meio-dia UTC)
    [InlineData("active", "2026-06-20T12:00:00", 1)] // futura: cai no mesmo grupo 1
    [InlineData("active", null, 2)] // sem prazo
    [InlineData("completed", null, 3)] // concluida sem prazo
    [InlineData("completed", "2026-06-14T12:00:00", 3)] // concluida vencida: rank 3 prevalece
    [InlineData("completed", "2026-06-15T12:00:00", 3)] // concluida hoje
    [InlineData("completed", "2026-06-20T12:00:00", 3)] // concluida com prazo futuro
    public void Rank_returns_group_for_status_and_due_date(string status, string? dueUtc, int expected) =>
        Assert.Equal(expected, TaskService.Rank(Task(status, dueUtc), TodayStart));

    [Fact]
    public void Rank_orders_groups_overdue_today_no_due_completed()
    {
        var overdue = Task("active", "2026-06-10T12:00:00");
        var today = Task("active", "2026-06-15T12:00:00");
        var noDue = Task("active", null);
        var completed = Task("completed", "2026-06-15T12:00:00");

        var ordered = new[] { completed, noDue, today, overdue }
            .OrderBy(t => TaskService.Rank(t, TodayStart))
            .ToList();

        Assert.Equal(new[] { overdue, today, noDue, completed }, ordered);
    }

    [Fact]
    public void Rank_is_independent_of_title_and_recurrence() // so o status e o prazo importam
    {
        var a = Task("active", "2026-06-15T12:00:00");
        a.Title = "A";
        a.RecurrenceId = Guid.NewGuid();
        var b = Task("active", "2026-06-15T12:00:00");
        b.Title = "B";

        Assert.Equal(TaskService.Rank(a, TodayStart), TaskService.Rank(b, TodayStart));
    }
}
