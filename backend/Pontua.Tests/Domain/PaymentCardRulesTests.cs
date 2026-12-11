using FluentAssertions;
using Pontua.Domain.Services;

namespace Pontua.Tests.Domain;

/// <summary>Regras puras do cartão e do titular (008 T012/T016, R-09): tabela de casos válidos e inválidos.</summary>
public class PaymentCardRulesTests
{
    private static readonly DateOnly TODAY = new(2026, 12, 10);

    [Theory]
    [InlineData("4111111111111111", true)]
    [InlineData("4111 1111 1111 1111", true)]
    [InlineData("4111-1111-1111-1111", true)]
    [InlineData("4222222222222", true)]
    [InlineData("378282246310005", true)]
    [InlineData("4111111111111112", false)]
    [InlineData("411111111111", false)]
    [InlineData("41111111111111111111", false)]
    [InlineData("4111a11111111111", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsValidNumber_ShouldApplyLuhnAndLength(string? number, bool expected) =>
        PaymentCardRules.IsValidNumber(number).Should().Be(expected);

    [Theory]
    [InlineData("12", "2026", true)]
    [InlineData("12", "26", true)]
    [InlineData("1", "2027", true)]
    [InlineData("01", "27", true)]
    [InlineData("11", "2026", false)]
    [InlineData("12", "2025", false)]
    [InlineData("13", "2030", false)]
    [InlineData("0", "2030", false)]
    [InlineData("05", "202", false)]
    [InlineData("ab", "2030", false)]
    [InlineData(null, null, false)]
    public void IsNotExpired_ShouldAcceptTheCurrentMonth_AndTwoOrFourDigitYears(string? month, string? year, bool expected) =>
        PaymentCardRules.IsNotExpired(month, year, TODAY).Should().Be(expected);

    [Theory]
    [InlineData("123", true)]
    [InlineData("1234", true)]
    [InlineData("12", false)]
    [InlineData("12345", false)]
    [InlineData("12a", false)]
    [InlineData(null, false)]
    public void IsValidCcv_ShouldRequireThreeOrFourDigits(string? ccv, bool expected) =>
        PaymentCardRules.IsValidCcv(ccv).Should().Be(expected);

    [Theory]
    [InlineData("01310-100", true)]
    [InlineData("01310100", true)]
    [InlineData("0131010", false)]
    [InlineData("01310-1000", false)]
    [InlineData("0131O100", false)]
    [InlineData(null, false)]
    public void IsValidPostalCode_ShouldRequireEightDigits(string? postalCode, bool expected) =>
        PaymentCardRules.IsValidPostalCode(postalCode).Should().Be(expected);

    [Theory]
    [InlineData("(11) 98765-4321", true)]
    [InlineData("1133334444", true)]
    [InlineData("987654321", false)]
    [InlineData("119876543210", false)]
    [InlineData("11 9876x4321", false)]
    [InlineData(null, false)]
    public void IsValidPhone_ShouldRequireTenOrElevenDigits(string? phone, bool expected) =>
        PaymentCardRules.IsValidPhone(phone).Should().Be(expected);

    [Theory]
    [InlineData("4111111111111111", "VISA")]
    [InlineData("5162306219378829", "MASTERCARD")]
    [InlineData("2223000048400011", "MASTERCARD")]
    [InlineData("378282246310005", "AMEX")]
    [InlineData("6362970000457013", "ELO")]
    [InlineData("6062825624254001", "HIPERCARD")]
    [InlineData("30569309025904", "DINERS")]
    [InlineData("6011111111111117", "DISCOVER")]
    [InlineData("3530111333300000", "JCB")]
    [InlineData("9999999999999995", "UNKNOWN")]
    [InlineData("", "UNKNOWN")]
    public void DetectBrand_ShouldUseThePrefix(string number, string brand) =>
        PaymentCardRules.DetectBrand(number).Should().Be(brand);

    [Fact]
    public void MaskForLog_ShouldShowOnlyBrandAndLastFour()
    {
        var masked = PaymentCardRules.MaskForLog("4111 1111 1111 1234");

        masked.Should().Be("VISA ••••1234");
        masked.Should().NotContain("41111111");
        PaymentCardRules.Last4("12").Should().BeEmpty();
    }
}
