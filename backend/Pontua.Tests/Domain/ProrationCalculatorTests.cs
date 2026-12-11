using FluentAssertions;
using Pontua.Domain.Services;

namespace Pontua.Tests.Domain;

/// <summary>
/// T058 (008, research R-03): crédito proporcional por tabela, em datas de Brasília e com o período real (meses de
/// calendário). O dia do início e o dia da troca contam como usados; <c>credit = floor(paid × remaining ÷ totalDays)</c>;
/// <c>total = max(list − credit, mínimo)</c>.
/// </summary>
public class ProrationCalculatorTests
{
    private const int MINIMUM = 500;
    private const int TEAM_MONTHLY = 3990;
    private const int BUSINESS_MONTHLY = 9990;

    private static DateOnly D(int year, int month, int day) => new(year, month, day);

    [Theory]
    // Mês de 31 dias (10/01 → 10/02), pago 39,90, destino 99,90.
    [InlineData("2027-01-10", "2027-02-10", "2027-01-10", 3990, 9990, 3861, 30, 31, 6129)] // dia da contratação: 1 dia usado
    [InlineData("2027-01-10", "2027-02-10", "2027-01-19", 3990, 9990, 2702, 21, 31, 7288)] // 10º dia
    [InlineData("2027-01-10", "2027-02-10", "2027-02-09", 3990, 9990, 0, 0, 31, 9990)]     // último dia: nada sobra
    // Mês de 28 dias (fevereiro não bissexto).
    [InlineData("2027-02-01", "2027-03-01", "2027-02-01", 3990, 9990, 3847, 27, 28, 6143)]
    // Mensal → anual do mesmo plano (troca de periodicidade).
    [InlineData("2027-01-10", "2027-02-10", "2027-01-20", 3990, 39900, 2574, 20, 31, 37326)]
    public void Compute_ShouldUseTheRealPeriod_AndCountStartAndChangeDaysAsUsed(
        string start, string end, string change, int paid, int list, int credit, int remaining, int totalDays, int total)
    {
        var quote = ProrationCalculator.Compute(paid, DateOnly.Parse(start), DateOnly.Parse(end), DateOnly.Parse(change),
            list, MINIMUM, blocked: false);

        quote.Should().Be(new ProrationQuote(list, credit, remaining, totalDays, total, false));
    }

    [Fact]
    public void Compute_YearlyInALeapYear_ShouldUse366Days()
    {
        var quote = ProrationCalculator.Compute(39900, D(2028, 1, 15), D(2029, 1, 15), D(2028, 1, 15), 95900, MINIMUM, false);

        quote.TotalDays.Should().Be(366);
        quote.ProrationDays.Should().Be(365);
        quote.ProrationCreditCents.Should().Be(39790, "39900 × 365 ÷ 366 = 39790,98 → truncado");
        quote.TotalAmountCents.Should().Be(56110);
    }

    [Fact]
    public void Compute_ShouldTruncateTheCreditToTheCent()
    {
        var quote = ProrationCalculator.Compute(1000, D(2027, 1, 1), D(2027, 1, 4), D(2027, 1, 2), 5000, MINIMUM, false);

        quote.ProrationCreditCents.Should().Be(333, "1000 × 1 ÷ 3 = 333,33");
        quote.TotalAmountCents.Should().Be(4667);
    }

    [Fact]
    public void Compute_ShouldGiveNoCredit_WhenTheCompanyIsBlocked()
    {
        var quote = ProrationCalculator.Compute(TEAM_MONTHLY, D(2027, 1, 10), D(2027, 2, 10), D(2027, 1, 12),
            BUSINESS_MONTHLY, MINIMUM, blocked: true);

        quote.ProrationCreditCents.Should().Be(0);
        quote.TotalAmountCents.Should().Be(BUSINESS_MONTHLY);
    }

    [Fact]
    public void Compute_ShouldGiveNoCredit_WithoutAConfirmedPaymentOpeningThePeriod()
    {
        var quote = ProrationCalculator.Compute(0, D(2027, 1, 10), D(2027, 2, 10), D(2027, 1, 12), BUSINESS_MONTHLY, MINIMUM, false);

        quote.ProrationCreditCents.Should().Be(0);
        quote.ProrationDays.Should().Be(0);
        quote.TotalAmountCents.Should().Be(BUSINESS_MONTHLY);
    }

    [Fact]
    public void Compute_ShouldGiveNoCredit_WhenThePeriodHasNotStarted()
    {
        var quote = ProrationCalculator.Compute(TEAM_MONTHLY, D(2027, 1, 10), D(2027, 2, 10), D(2027, 1, 9), BUSINESS_MONTHLY, MINIMUM, false);

        quote.ProrationCreditCents.Should().Be(0);
        quote.TotalAmountCents.Should().Be(BUSINESS_MONTHLY);
    }

    [Fact]
    public void Compute_ShouldApplyTheMinimumCharge_AndLoseTheExcessCredit()
    {
        var quote = ProrationCalculator.Compute(TEAM_MONTHLY, D(2027, 1, 10), D(2027, 2, 10), D(2027, 1, 10), 600, MINIMUM, false);

        quote.ProrationCreditCents.Should().Be(3861);
        quote.TotalAmountCents.Should().Be(MINIMUM);
        quote.MinimumApplied.Should().BeTrue();
    }

    [Fact]
    public void NoCredit_ShouldRaiseAListPriceBelowTheMinimum()
    {
        ProrationQuote.NoCredit(300, MINIMUM).Should().Be(new ProrationQuote(300, 0, 0, 0, MINIMUM, true));
        ProrationQuote.NoCredit(BUSINESS_MONTHLY, MINIMUM).MinimumApplied.Should().BeFalse();
    }
}
