using HomeManager.API.Models.Finance;
using HomeManager.API.Services.Finance;

namespace HomeManager.API.Tests.Unit;

/// <summary>Example of a pure unit test: no ApiFactory, no Docker. Uses an internal static helper.</summary>
public sealed class ExampleCalcRefMonthTests
{
    private static FinanceAccount Card(int? closeDay, bool closeMonthIsNext = false) =>
        new() { Type = "cc", CloseDay = closeDay, CloseMonthIsNext = closeMonthIsNext };

    [Theory]
    [InlineData("2026-04-10", "2026-04")] // closing day itself stays in the month
    [InlineData("2026-04-11", "2026-05")] // after closing day: next invoice
    [InlineData("2026-12-31", "2027-01")] // year rollover
    public void Card_closing_in_same_month(string date, string expected) =>
        Assert.Equal(expected, FinanceService.CalcRefMonth(DateOnly.Parse(date), Card(10)));

    [Fact]
    public void Non_card_account_uses_the_month_of_the_date() =>
        Assert.Equal("2026-06", FinanceService.CalcRefMonth(new DateOnly(2026, 6, 30), new FinanceAccount { Type = "account" }));
}
