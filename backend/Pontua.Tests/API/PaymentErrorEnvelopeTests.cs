using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Pontua.API.Extensions;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Services;
using Pontua.DTO;
using Pontua.DTO.Billing;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Tests.Support;

namespace Pontua.Tests.API;

/// <summary>
/// Códigos do envelope de erro do pagamento (005 T011; 008 T010/T016, contracts/api.md › Códigos de erro): status, código,
/// mensagens fixas, <c>dados</c> e o 500 fixo das rotas de pagamento — nunca a mensagem do provedor.
/// </summary>
public class PaymentErrorEnvelopeTests
{
    [Fact]
    public void PaymentUnavailableException_ShouldBe503WithCode()
    {
        var exception = new PaymentUnavailableException();

        ControllerErrorExtensions.StatusCodeFor(exception).Should().Be(503);
        var result = ControllerErrorExtensions.ToErrorResult(exception);
        result.Codigo.Should().Be("payment_unavailable");
        result.Mensagem.Should().Be("Pagamento temporariamente indisponível. Tente de novo mais tarde.");
    }

    [Theory]
    [InlineData(false, "O cartão foi recusado. Use outro cartão.")]
    [InlineData(true, "O cartão salvo foi recusado. Use outro cartão.")]
    public void PaymentRefused_ShouldBe402WithTheRefusedPaymentInData(bool savedCard, string message)
    {
        var payment = new PaymentDetailInfo { PaymentId = 41, Status = "declined", Method = "creditCard" };
        var exception = new PaymentRefusedException(payment, savedCard);

        ControllerErrorExtensions.StatusCodeFor(exception).Should().Be(402);
        var result = ControllerErrorExtensions.ToErrorResult(exception);
        result.Codigo.Should().Be("payment_refused");
        result.Mensagem.Should().Be(message);
        result.Dados.Should().BeSameAs(payment);
        JsonSerializer.Serialize(result).Should().Contain("\"dados\":{").And.Contain("\"paymentId\":41");
    }

    [Fact]
    public void PaymentPending_ShouldBe409WithThePendingPayment()
    {
        var pending = new PaymentDetailInfo { PaymentId = 7, Status = "pending" };
        var exception = new PaymentPendingException(pending);

        ControllerErrorExtensions.StatusCodeFor(exception).Should().Be(409);
        var result = ControllerErrorExtensions.ToErrorResult(exception);
        result.Codigo.Should().Be("payment_pending");
        result.Mensagem.Should().Be("Já existe um pagamento aguardando para esta contratação.");
        result.Dados.Should().BeSameAs(pending);
    }

    [Theory]
    [MemberData(nameof(FixedCodes))]
    public void CodedPaymentErrors_ShouldHaveStatusCodeAndFixedMessage(DomainException exception, int status, string code, string message)
    {
        ControllerErrorExtensions.StatusCodeFor(exception).Should().Be(status);
        var result = ControllerErrorExtensions.ToErrorResult(exception);
        result.Codigo.Should().Be(code);
        result.Mensagem.Should().Be(message);
        result.Dados.Should().BeNull();
    }

    public static TheoryData<DomainException, int, string, string> FixedCodes() => new()
    {
        { new CardInvalidException(), 400, "card_invalid", "Não foi possível processar o cartão. Confira os dados." },
        { new PayerInvalidException(), 400, "payer_invalid",
            "Não foi possível gerar a cobrança. Confira o CPF ou CNPJ e os dados de cobrança." },
        { new SavedCardUnavailableException(), 400, "saved_card_unavailable", "Não há cartão salvo. Use outro cartão." },
        { new SavedCardUnavailableException(otherPayer: true), 400, "saved_card_unavailable",
            "O cartão salvo não vale mais para estes dados de cobrança. Use outro cartão." },
        { new PaymentNotPayableException(), 422, "payment_not_payable", "Só é possível pagar uma cobrança pendente." }
    };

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
    public void GatewayRejection_ShouldBecomePayerInvalidOnTheField_WithTheFixedMessage()
    {
        var translated = GatewayErrors.Translate(
            new PaymentGatewayFailureException(PaymentGatewayFailureKind.Rejected, "O CPF 52998224725 informado é inválido.", "cpfCnpj"));

        ControllerErrorExtensions.StatusCodeFor(translated).Should().Be(400);
        var result = ControllerErrorExtensions.ToErrorResult(translated);
        result.Codigo.Should().Be("payer_invalid");
        result.Erros.Should().ContainSingle(e => e.Campo == "cpfCnpj" && e.Mensagem == PayerInvalidException.DEFAULT_MESSAGE);
        JsonSerializer.Serialize(result).Should().NotContain("52998224725", "a mensagem do provedor nunca é repassada");
    }

    [Fact]
    public void GatewayUnavailable_ShouldBecome503()
    {
        var translated = GatewayErrors.Translate(new PaymentGatewayFailureException(PaymentGatewayFailureKind.Unavailable, "HTTP 500"));

        translated.Should().BeOfType<PaymentUnavailableException>();
        translated.Message.Should().NotContain("HTTP 500");
    }

    [Fact]
    public void PaymentServerError_ShouldReturnTheFixedMessage_AndNeverLogOrReturnTheExceptionMessage()
    {
        var logger = new ListLogger<PaymentErrorEnvelopeTests>();
        var services = new ServiceCollection().AddSingleton<ILoggerFactory>(new SingleLoggerFactory(logger)).BuildServiceProvider();
        var controller = new TestController
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { RequestServices = services } }
        };
        const string leaked = "Asaas: 5162306219378829 ccv 318";

        var result = controller.PaymentServerError(new InvalidOperationException(leaked));

        result.StatusCode.Should().Be(500);
        var body = result.Value.Should().BeOfType<ErrorResult>().Which;
        body.Mensagem.Should().Be("Não foi possível concluir o pagamento agora. Tente de novo em instantes.");
        JsonSerializer.Serialize(body).Should().NotContain("5162306219378829").And.NotContain("Asaas");
        logger.All.Should().Contain("InvalidOperationException").And.NotContain("5162306219378829").And.NotContain("ccv 318");
    }

    private sealed class TestController : ControllerBase
    {
    }

    private sealed class SingleLoggerFactory : ILoggerFactory
    {
        private readonly ILogger _logger;

        public SingleLoggerFactory(ILogger logger) => _logger = logger;

        public ILogger CreateLogger(string categoryName) => _logger;

        public void AddProvider(ILoggerProvider provider)
        {
        }

        public void Dispose()
        {
        }
    }
}
