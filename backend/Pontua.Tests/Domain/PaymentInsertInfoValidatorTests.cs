using FluentAssertions;
using FluentValidation.Results;
using Moq;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Validators;
using Pontua.DTO.Billing;

namespace Pontua.Tests.Domain;

/// <summary>
/// Bloco de pagamento (008 T012/T016, contracts/api.md): mensagens fixas, nunca o valor enviado; titular com nome, e-mail e
/// CPF/CNPJ opcionais (vazios = dados de cobrança da empresa); cartão salvo exclusivo com cartão digitado.
/// </summary>
public class PaymentInsertInfoValidatorTests
{
    private const string NUMBER = "5162306219378829";
    private const string CCV = "318";

    // 10/12/2026 02:00 UTC = 09/12/2026 23:00 em Brasília.
    private static readonly DateTime NOW = new(2026, 12, 10, 2, 0, 0, DateTimeKind.Utc);

    private readonly PaymentInsertInfoValidator _validator;

    public PaymentInsertInfoValidatorTests()
    {
        var clock = new Mock<IClock>();
        clock.SetupGet(c => c.UtcNow).Returns(NOW);
        _validator = new PaymentInsertInfoValidator(clock.Object);
    }

    private static PaymentInsertInfo Card(Action<CreditCardInfo>? card = null, Action<CreditCardHolderInfo>? holder = null)
    {
        var info = new PaymentInsertInfo
        {
            Method = PaymentInsertInfo.METHOD_CREDIT_CARD,
            CreditCard = new CreditCardInfo { HolderName = "MARIA S SOUZA", Number = NUMBER, ExpiryMonth = "05", ExpiryYear = "2030", Ccv = CCV },
            CreditCardHolder = new CreditCardHolderInfo { PostalCode = "01310-100", AddressNumber = "100", Phone = "(11) 98765-4321" }
        };
        card?.Invoke(info.CreditCard);
        holder?.Invoke(info.CreditCardHolder);
        return info;
    }

    private ValidationResult Validate(PaymentInsertInfo info) => _validator.Validate(info);

    [Theory]
    [InlineData("pix")]
    [InlineData("boleto")]
    [InlineData("creditCard")]
    public void Method_ShouldAcceptTheThreeMethods(string method)
    {
        var info = method == "creditCard" ? Card() : new PaymentInsertInfo { Method = method };

        Validate(info).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("debitCard")]
    [InlineData("")]
    [InlineData(null)]
    public void Method_ShouldRejectOthers(string? method)
    {
        var result = Validate(new PaymentInsertInfo { Method = method });

        result.Errors.Should().ContainSingle(e => e.ErrorMessage == "Forma de pagamento inválida.");
    }

    [Fact]
    public void TypedCard_WithoutHolderNameEmailOrDocument_ShouldBeValid_BecauseTheCompanyBillingDataIsUsed()
    {
        Validate(Card()).IsValid.Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(InvalidFields))]
    public void InvalidField_ShouldReturnTheFixedMessageOnTheField_WithoutEchoingTheValue(string field, string message,
        string echoed, Action<CreditCardInfo>? card, Action<CreditCardHolderInfo>? holder)
    {
        var result = Validate(Card(card, holder));

        result.Errors.Should().Contain(e => e.PropertyName == field && e.ErrorMessage == message);
        string.Join(" ", result.Errors.Select(e => e.ErrorMessage)).Should().NotContain(echoed);
    }

    public static TheoryData<string, string, string, Action<CreditCardInfo>?, Action<CreditCardHolderInfo>?> InvalidFields() => new()
    {
        { "CreditCard.Number", "Número do cartão inválido.", "5162306219378828", c => c.Number = "5162306219378828", null },
        { "CreditCard.HolderName", "Informe o nome impresso no cartão.", "MARIA", c => c.HolderName = " ", null },
        { "CreditCard.ExpiryYear", "Validade do cartão vencida.", "2026", c => { c.ExpiryMonth = "11"; c.ExpiryYear = "2026"; }, null },
        { "CreditCard.Ccv", "Código de segurança inválido.", "31", c => c.Ccv = "31", null },
        { "CreditCardHolder.Name", "Informe o nome do titular do cartão.", "M", null, h => h.Name = "M" },
        { "CreditCardHolder.CpfCnpj", "CPF ou CNPJ inválido.", "52998224724", null, h => h.CpfCnpj = "52998224724" },
        { "CreditCardHolder.Email", "E-mail inválido.", "maria@", null, h => h.Email = "maria@" },
        { "CreditCardHolder.PostalCode", "CEP inválido.", "0131010", null, h => h.PostalCode = "0131010" },
        { "CreditCardHolder.AddressNumber", "Informe o número do endereço.", "xx", null, h => h.AddressNumber = "" },
        { "CreditCardHolder.Phone", "Telefone inválido.", "98765", null, h => h.Phone = "98765" }
    };

    [Fact]
    public void Expiry_ShouldAcceptTheCurrentMonthInBrasilia()
    {
        // Em UTC já é 10/12, em Brasília ainda é 09/12: dezembro/2026 vale.
        Validate(Card(c => { c.ExpiryMonth = "12"; c.ExpiryYear = "26"; })).IsValid.Should().BeTrue();
    }

    [Fact]
    public void HolderFields_WhenFilledAndValid_ShouldBeAccepted()
    {
        var info = Card(holder: h => { h.Name = "Maria Souza"; h.Email = "maria@padaria.com"; h.CpfCnpj = "529.982.247-25"; });

        Validate(info).IsValid.Should().BeTrue();
    }

    [Fact]
    public void TypedCard_WithoutHolderBlock_ShouldRequirePostalCodeNumberAndPhone()
    {
        var info = Card();
        info.CreditCardHolder = null;

        Validate(info).Errors.Select(e => e.PropertyName).Should().BeEquivalentTo(
            "CreditCardHolder.PostalCode", "CreditCardHolder.AddressNumber", "CreditCardHolder.Phone");
    }

    [Fact]
    public void UseSavedCard_ShouldNotRequireCardData()
    {
        Validate(new PaymentInsertInfo { Method = "creditCard", UseSavedCard = true }).IsValid.Should().BeTrue();
    }

    [Fact]
    public void UseSavedCard_WithAnotherCard_ShouldFail()
    {
        var info = Card();
        info.UseSavedCard = true;

        Validate(info).Errors.Should().ContainSingle(e => e.ErrorMessage == "Para usar o cartão salvo, não envie os dados de outro cartão.");
    }

    [Theory]
    [InlineData("pix")]
    [InlineData("boleto")]
    public void SaveCard_ShouldOnlyBeAllowedWithATypedCard(string method)
    {
        Validate(new PaymentInsertInfo { Method = method, SaveCard = true }).Errors
            .Should().ContainSingle(e => e.ErrorMessage == "O cartão salvo só vale no pagamento com cartão de crédito.");
        var card = Card();
        card.SaveCard = true;
        Validate(card).IsValid.Should().BeTrue();
    }

    [Fact]
    public void PixOrBoleto_ShouldIgnoreCardFields()
    {
        Validate(new PaymentInsertInfo { Method = "pix", CreditCard = new CreditCardInfo { Number = "1" } }).IsValid.Should().BeTrue();
    }

    [Fact]
    public void CardDtos_ShouldNeverPrintTheirContent()
    {
        var info = Card();

        info.ToString().Should().Be("***");
        info.CreditCard!.ToString().Should().Be("***");
        info.CreditCardHolder!.ToString().Should().Be("***");
    }
}
