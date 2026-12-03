using FluentAssertions;
using Pontua.API.Extensions;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Services;
using Pontua.Infra.Interfaces.AppServices;

namespace Pontua.Tests.API;

/// <summary>Códigos novos do envelope de erro (005, T011, contracts/api.md › Envelope de erro).</summary>
public class PaymentErrorEnvelopeTests
{
    [Fact]
    public void PaymentGatewayException_ShouldBe503WithCode()
    {
        var exception = new PaymentGatewayException();

        ControllerErrorExtensions.StatusCodeFor(exception).Should().Be(503);
        var result = ControllerErrorExtensions.ToErrorResult(exception);
        result.Codigo.Should().Be("payment_gateway_unavailable");
        result.Mensagem.Should().Be("Não foi possível falar com o serviço de pagamento. Tente de novo em instantes.");
    }

    [Fact]
    public void BillingProfileRequired_ShouldBe422WithCode()
    {
        var exception = new BillingProfileRequiredException();

        ControllerErrorExtensions.StatusCodeFor(exception).Should().Be(422);
        ControllerErrorExtensions.ToErrorResult(exception).Codigo.Should().Be("billing_profile_required");
        exception.Message.Should().Be("Informe os dados de cobrança antes de contratar.");
    }

    [Theory]
    [InlineData(true, "A empresa está bloqueada por falta de pagamento. Pague a cobrança pendente ou mude para o plano Grátis.")]
    [InlineData(false, "A empresa está bloqueada por falta de pagamento. Fale com o responsável pela empresa.")]
    public void CompanyBlocked_ShouldBe422WithMessageByRole(bool isOwner, string message)
    {
        var exception = new CompanyBlockedException(isOwner);

        ControllerErrorExtensions.StatusCodeFor(exception).Should().Be(422);
        ControllerErrorExtensions.ToErrorResult(exception).Codigo.Should().Be("company_blocked");
        exception.Message.Should().Be(message);
    }

    [Fact]
    public void GatewayRejection_ShouldBecome400OnTheField()
    {
        var translated = GatewayErrors.Translate(
            new PaymentGatewayFailureException(PaymentGatewayFailureKind.Rejected, "CPF inválido.", "cpfCnpj"));

        ControllerErrorExtensions.StatusCodeFor(translated).Should().Be(400);
        ControllerErrorExtensions.ToErrorResult(translated).Erros.Should()
            .ContainSingle(e => e.Campo == "cpfCnpj" && e.Mensagem == "CPF inválido.");
    }

    [Fact]
    public void GatewayUnavailable_ShouldBecome503()
    {
        var translated = GatewayErrors.Translate(new PaymentGatewayFailureException(PaymentGatewayFailureKind.Unavailable, "HTTP 500"));

        translated.Should().BeOfType<PaymentGatewayException>();
        translated.Message.Should().NotContain("HTTP 500");
    }
}
