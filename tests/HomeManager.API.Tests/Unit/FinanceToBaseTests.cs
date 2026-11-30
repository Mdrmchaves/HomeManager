using System.Globalization;
using HomeManager.API.Services.Finance;

namespace HomeManager.API.Tests.Unit;

/// <summary>Conversao para a moeda base: FinanceService.ToBase. Sem banco, sem ApiFactory.</summary>
public sealed class FinanceToBaseTests
{
    private static decimal D(string s) => decimal.Parse(s, CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("100", "USD", "5.25", "525")]
    [InlineData("10", "EUR", "6", "60")]
    [InlineData("-50", "USD", "2", "-100")]      // valor negativo (estorno) e convertido do mesmo jeito
    [InlineData("80", "BRL", "1", "80")]         // moeda base com taxa 1
    [InlineData("0", "USD", "5.25", "0")]
    public void ToBase_currency_present_multiplies_by_rate(string amount, string currency, string rate, string expected)
    {
        var rates = new Dictionary<string, decimal> { [currency] = D(rate) };

        var result = FinanceService.ToBase(D(amount), currency, rates);

        Assert.Equal(D(expected), result);
    }

    [Theory]
    [InlineData("100", "USD")]
    [InlineData("0.01", "PYG")]
    // BUG?: moeda ausente do dicionario de taxas cai no fallback silencioso rate=1 e devolve o valor original
    // (ex.: 100 USD tratado como 100 BRL). Nao ha erro nem log; o teste descreve o comportamento atual.
    public void ToBase_currency_missing_from_rates_returns_original_amount(string amount, string currency)
    {
        var rates = new Dictionary<string, decimal> { ["EUR"] = 6m };

        var result = FinanceService.ToBase(D(amount), currency, rates);

        Assert.Equal(D(amount), result);
    }

    [Fact]
    public void ToBase_empty_rates_returns_original_amount()
    {
        // BUG?: mesmo caso do fallback silencioso acima, com o dicionario vazio (ex.: falha do Frankfurter).
        var result = FinanceService.ToBase(123.45m, "USD", new Dictionary<string, decimal>());

        Assert.Equal(123.45m, result);
    }

    [Theory]
    [InlineData("100", "USD")]
    [InlineData("42.50", "EUR")]
    // BUG?: taxa zero e tratada como "sem taxa": o valor original e devolvido, em vez de zerar ou falhar.
    // Taxa 0 vinda de fonte externa mistura moedas na soma sem nenhum aviso.
    public void ToBase_zero_rate_returns_original_amount(string amount, string currency)
    {
        var rates = new Dictionary<string, decimal> { [currency] = 0m };

        var result = FinanceService.ToBase(D(amount), currency, rates);

        Assert.Equal(D(amount), result);
    }
}
