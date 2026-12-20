using FluentAssertions;
using Pontua.Domain.Services;

namespace Pontua.Tests.Domain;

/// <summary>Feriados nacionais calculados (014, T016; R-05) contra o calendário oficial de 2025, 2026 e 2027.</summary>
public class BrazilNationalHolidaysTests
{
    [Theory]
    [InlineData(2025, "2025-04-20")]
    [InlineData(2026, "2026-04-05")]
    [InlineData(2027, "2027-03-28")]
    [InlineData(2019, "2019-04-21")]
    [InlineData(2038, "2038-04-25")]
    public void Easter_ShouldMatchGregorianCalendar(int year, string expected)
    {
        BrazilNationalHolidays.Easter(year).Should().Be(DateOnly.Parse(expected));
    }

    [Theory]
    [InlineData(2025, "2025-03-03", "2025-03-04", "2025-04-18", "2025-06-19")]
    [InlineData(2026, "2026-02-16", "2026-02-17", "2026-04-03", "2026-06-04")]
    [InlineData(2027, "2027-02-08", "2027-02-09", "2027-03-26", "2027-05-27")]
    public void For_ShouldComputeMovableHolidays(int year, string carnivalMonday, string carnivalTuesday, string goodFriday, string corpusChristi)
    {
        var holidays = BrazilNationalHolidays.For(year).ToDictionary(h => h.Key, h => h.Date);

        holidays["carnival-monday"].Should().Be(DateOnly.Parse(carnivalMonday));
        holidays["carnival-tuesday"].Should().Be(DateOnly.Parse(carnivalTuesday));
        holidays["good-friday"].Should().Be(DateOnly.Parse(goodFriday));
        holidays["corpus-christi"].Should().Be(DateOnly.Parse(corpusChristi));
    }

    [Theory]
    [InlineData(2025)]
    [InlineData(2026)]
    [InlineData(2027)]
    public void For_ShouldListFixedHolidaysOrderedByDate(int year)
    {
        var holidays = BrazilNationalHolidays.For(year);

        holidays.Select(h => h.Date).Should().BeInAscendingOrder();
        holidays.Select(h => h.Key).Should().OnlyHaveUniqueItems();
        holidays.Should().HaveCount(13);
        var fixedDays = holidays.Where(h => !h.Key.StartsWith("carnival") && h.Key is not ("good-friday" or "corpus-christi"))
            .Select(h => (h.Date.Month, h.Date.Day, h.Name));
        fixedDays.Should().Equal(
            (1, 1, "Confraternização Universal"),
            (4, 21, "Tiradentes"),
            (5, 1, "Dia do Trabalho"),
            (9, 7, "Independência do Brasil"),
            (10, 12, "Nossa Senhora Aparecida"),
            (11, 2, "Finados"),
            (11, 15, "Proclamação da República"),
            (11, 20, "Dia Nacional de Zumbi e da Consciência Negra"),
            (12, 25, "Natal"));
    }

    [Fact]
    public void For_ShouldNotIncludeBlackConsciousnessDay_BeforeTheLaw()
    {
        BrazilNationalHolidays.For(2023).Should().NotContain(h => h.Key == "black-consciousness");
        BrazilNationalHolidays.For(2024).Should().Contain(h => h.Key == "black-consciousness" && h.Date == new DateOnly(2024, 11, 20));
    }

    [Fact]
    public void For_ShouldRejectYearOutOfRange()
    {
        FluentActions.Invoking(() => BrazilNationalHolidays.For(1999)).Should().Throw<ArgumentOutOfRangeException>();
    }
}
