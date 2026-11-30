using HomeManager.API.Services.Finance;

namespace HomeManager.API.Tests.Unit;

/// <summary>Proxima ocorrencia mensal de pagamentos fixos/parcelas: FinanceService.NextMonthlyOccurrence
/// e PlanningService.NextOccurrenceFrom (mesma regra, implementacoes separadas). Sem banco, sem ApiFactory.</summary>
public sealed class FinanceSchedulingTests
{
    [Theory]
    [InlineData("2026-06-15", 10, "2026-07-10")] // dia ja passou no mes: proximo mes
    [InlineData("2026-06-15", 15, "2026-06-15")] // dia de hoje
    [InlineData("2026-06-15", 20, "2026-06-20")] // dia ainda por vir no mes
    [InlineData("2026-06-15", 1, "2026-07-01")]
    [InlineData("2026-06-15", 31, "2026-06-30")] // junho tem 30 dias: clampa no ultimo dia
    [InlineData("2026-03-31", 30, "2026-04-30")] // passou e o mes seguinte tem 30 dias
    [InlineData("2026-02-10", 31, "2026-02-28")] // fevereiro sem 31: clampa
    [InlineData("2026-02-28", 31, "2026-02-28")] // hoje e o ultimo dia do mes clampado
    [InlineData("2026-02-10", 29, "2026-02-28")] // ano nao bissexto
    [InlineData("2028-02-10", 29, "2028-02-29")] // ano bissexto
    [InlineData("2026-01-31", 31, "2026-01-31")] // hoje, dia 31
    [InlineData("2026-01-31", 30, "2026-02-28")] // dia 30 ja passou em janeiro; fevereiro clampa
    [InlineData("2026-12-15", 5, "2027-01-05")] // virada de ano
    public void NextMonthlyOccurrence_returns_expected_date(string today, int day, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), FinanceService.NextMonthlyOccurrence(DateOnly.Parse(today), day));

    [Theory]
    [InlineData("2026-06-15", 10, "2026-07-10")]
    [InlineData("2026-06-15", 15, "2026-06-15")]
    [InlineData("2026-06-15", 20, "2026-06-20")]
    [InlineData("2026-06-15", 1, "2026-07-01")]
    [InlineData("2026-06-15", 31, "2026-06-30")]
    [InlineData("2026-03-31", 30, "2026-04-30")]
    [InlineData("2026-02-10", 31, "2026-02-28")]
    [InlineData("2026-02-28", 31, "2026-02-28")]
    [InlineData("2026-02-10", 29, "2026-02-28")]
    [InlineData("2028-02-10", 29, "2028-02-29")]
    [InlineData("2026-01-31", 31, "2026-01-31")]
    [InlineData("2026-01-31", 30, "2026-02-28")]
    [InlineData("2026-12-15", 5, "2027-01-05")]
    public void NextOccurrenceFrom_returns_expected_date(string from, int day, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), PlanningService.NextOccurrenceFrom(DateOnly.Parse(from), day));
}
