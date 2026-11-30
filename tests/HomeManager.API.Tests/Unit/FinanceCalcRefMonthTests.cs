using HomeManager.API.Models.Finance;
using HomeManager.API.Services.Finance;

namespace HomeManager.API.Tests.Unit;

/// <summary>Regras puras do ciclo de fatura: FinanceService.CalcRefMonth. Sem banco, sem ApiFactory.</summary>
public sealed class FinanceCalcRefMonthTests
{
    private static FinanceAccount Card(int? closeDay, bool closeMonthIsNext = false) =>
        new() { Type = "cc", CloseDay = closeDay, CloseMonthIsNext = closeMonthIsNext };

    private static string RefMonth(string date, FinanceAccount? account) =>
        FinanceService.CalcRefMonth(DateOnly.Parse(date), account);

    [Theory]
    [InlineData("2026-04-01", "2026-04")]
    [InlineData("2026-04-30", "2026-04")]
    [InlineData("2026-12-31", "2026-12")]
    public void CalcRefMonth_account_non_card_uses_month_of_date(string date, string expected) =>
        Assert.Equal(expected, RefMonth(date, new FinanceAccount { Type = "account", CloseDay = 10 }));

    [Fact]
    public void CalcRefMonth_null_account_uses_month_of_date() =>
        Assert.Equal("2026-06", RefMonth("2026-06-30", null));

    [Theory]
    [InlineData("2026-04-09", "2026-04")]
    [InlineData("2026-04-10", "2026-04")] // dia de fechamento ainda fica no mes
    [InlineData("2026-04-11", "2026-05")] // depois do fechamento vai para a fatura seguinte
    [InlineData("2026-12-10", "2026-12")]
    [InlineData("2026-12-11", "2027-01")]
    [InlineData("2026-12-31", "2027-01")] // virada de ano
    public void CalcRefMonth_standard_card_close_day_10_boundaries(string date, string expected) =>
        Assert.Equal(expected, RefMonth(date, Card(10)));

    [Theory]
    [InlineData("2026-05-01", "2026-04")] // ate o dia de fechamento (2) cai na fatura do mes anterior
    [InlineData("2026-05-02", "2026-04")]
    [InlineData("2026-05-03", "2026-05")]
    [InlineData("2026-04-18", "2026-04")]
    [InlineData("2026-01-01", "2025-12")] // virada de ano no sentido inverso
    [InlineData("2026-01-03", "2026-01")]
    public void CalcRefMonth_card_closing_in_next_month_close_day_2(string date, string expected) =>
        Assert.Equal(expected, RefMonth(date, Card(2, closeMonthIsNext: true)));

    [Theory]
    [InlineData("2026-04-11")]
    [InlineData("2026-04-30")]
    public void CalcRefMonth_card_without_close_day_uses_month_of_date(string date)
    {
        var expected = DateOnly.Parse(date).ToString("yyyy-MM");
        Assert.Equal(expected, RefMonth(date, Card(null)));
    }

    [Theory]
    [InlineData("2026-04-11")]
    [InlineData("2026-05-01")]
    public void CalcRefMonth_card_without_close_day_ignores_close_month_is_next(string date)
    {
        var expected = DateOnly.Parse(date).ToString("yyyy-MM");
        Assert.Equal(expected, RefMonth(date, Card(null, closeMonthIsNext: true)));
    }
}
