using HomeManager.API.Services.Tasks;

namespace HomeManager.API.Tests.Unit;

/// <summary>Primeira ocorrencia de uma recorrencia de tarefa: TaskService.FirstOccurrenceFrom.
/// Convencao: weekly usa Domingo=1 ... Sabado=7. Sem banco, sem ApiFactory.</summary>
public sealed class TaskFirstOccurrenceTests
{
    // 2026-06-15 e uma segunda-feira (DayOfWeek.Monday -> dow 2).
    private static readonly DateOnly Monday = new(2026, 6, 15);

    [Theory]
    [InlineData("2026-06-15", null)]
    [InlineData("2026-06-15", 3)] // recurrence_day e ignorado no daily
    [InlineData("2026-02-28", null)]
    public void FirstOccurrenceFrom_daily_returns_from_date(string from, int? recurrenceDay) =>
        Assert.Equal(DateOnly.Parse(from), TaskService.FirstOccurrenceFrom(DateOnly.Parse(from), "daily", recurrenceDay));

    [Theory]
    // from = segunda 2026-06-15; cada recurrence_day de 1 (Domingo) a 7 (Sabado)
    [InlineData(1, "2026-06-21")] // Domingo: 6 dias a frente
    [InlineData(2, "2026-06-15")] // Segunda: o proprio dia
    [InlineData(3, "2026-06-16")] // Terca
    [InlineData(4, "2026-06-17")] // Quarta
    [InlineData(5, "2026-06-18")] // Quinta
    [InlineData(6, "2026-06-19")] // Sexta
    [InlineData(7, "2026-06-20")] // Sabado
    public void FirstOccurrenceFrom_weekly_from_monday_maps_domingo_1_to_sabado_7(int recurrenceDay, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), TaskService.FirstOccurrenceFrom(Monday, "weekly", recurrenceDay));

    [Theory]
    [InlineData("2026-06-13", 7, "2026-06-13")] // sabado caindo no proprio sabado
    [InlineData("2026-06-13", 1, "2026-06-14")] // sabado -> domingo seguinte
    [InlineData("2026-06-14", 1, "2026-06-14")] // domingo caindo no proprio domingo
    [InlineData("2026-06-14", 6, "2026-06-19")] // domingo -> sexta seguinte
    [InlineData("2026-06-15", 2, "2026-06-15")] // segunda, igual a from
    public void FirstOccurrenceFrom_weekly_candidate_within_seven_days(string from, int recurrenceDay, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), TaskService.FirstOccurrenceFrom(DateOnly.Parse(from), "weekly", recurrenceDay));

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(8)]
    // BUG?: weekly sem recurrence_day valido nunca casa com nenhum dia da semana e cai no fallback
    // "return from": a primeira ocorrencia vira hoje, sem erro. O teste descreve esse comportamento atual.
    public void FirstOccurrenceFrom_weekly_invalid_day_falls_back_to_from(int? recurrenceDay) =>
        Assert.Equal(Monday, TaskService.FirstOccurrenceFrom(Monday, "weekly", recurrenceDay));

    [Theory]
    [InlineData("2026-06-15", 10, "2026-07-10")] // dia ja passou no mes: proximo mes
    [InlineData("2026-06-15", 15, "2026-06-15")] // dia de hoje
    [InlineData("2026-06-15", 20, "2026-06-20")] // dia ainda por vir
    [InlineData("2026-06-15", 31, "2026-06-30")] // junho tem 30 dias: clampa
    [InlineData("2026-02-10", 31, "2026-02-28")] // fevereiro nao bissexto
    [InlineData("2026-02-28", 31, "2026-02-28")] // hoje e o ultimo dia clampado
    [InlineData("2026-02-10", 29, "2026-02-28")]
    [InlineData("2028-02-10", 29, "2028-02-29")] // bissexto
    [InlineData("2026-01-31", 31, "2026-01-31")] // hoje, dia 31
    [InlineData("2026-01-31", 30, "2026-02-28")] // dia 30 ja passou; fevereiro clampa
    [InlineData("2026-03-31", 30, "2026-04-30")]
    [InlineData("2026-12-15", 1, "2027-01-01")] // virada de ano
    public void FirstOccurrenceFrom_monthly_returns_expected_date(string from, int recurrenceDay, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), TaskService.FirstOccurrenceFrom(DateOnly.Parse(from), "monthly", recurrenceDay));

    [Fact]
    public void FirstOccurrenceFrom_monthly_without_recurrence_day_throws() =>
        // BUG?: monthly sem recurrence_day estoura InvalidOperationException (recurrenceDay!.Value) em vez de
        // um erro de validacao. Em CreateTaskAsync isso cai no catch geral. O teste descreve o comportamento atual.
        Assert.Throws<InvalidOperationException>(() => TaskService.FirstOccurrenceFrom(Monday, "monthly", null));

    [Theory]
    [InlineData("yearly")]
    [InlineData("")]
    // Padrao desconhecido cai no "return from" final. A validacao fica fora desta funcao; o teste descreve o atual.
    public void FirstOccurrenceFrom_unknown_pattern_returns_from(string pattern) =>
        Assert.Equal(Monday, TaskService.FirstOccurrenceFrom(Monday, pattern, 3));
}
