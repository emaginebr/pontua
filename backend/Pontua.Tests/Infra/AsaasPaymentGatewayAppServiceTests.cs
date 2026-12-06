using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Pontua.DTO.Asaas;
using Pontua.DTO.Payments;
using Pontua.DTO.Settings;
using Pontua.Infra.AppServices;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Tests.Support;

namespace Pontua.Tests.Infra;

/// <summary>Porta de pagamento sobre o Asaas (T007): tradução de status, cliente reaproveitado, assinatura e erros.</summary>
public class AsaasPaymentGatewayAppServiceTests
{
    private readonly Mock<IAsaasAppService> _asaas = new();

    private readonly ListLogger<AsaasPaymentGatewayAppService> _logger = new();

    private AsaasPaymentGatewayAppService CreateSut(AsaasEnvironment environment = AsaasEnvironment.Sandbox,
        string frontendBaseUrl = "", bool redirectAfterPayment = true) =>
        new(_asaas.Object,
            Options.Create(new AsaasSettings { Environment = environment, RedirectAfterPayment = redirectAfterPayment }),
            Options.Create(new AppSettings { FrontendBaseUrl = frontendBaseUrl }), _logger);

    [Theory]
    [InlineData(AsaasEnvironment.Sandbox, "sandbox")]
    [InlineData(AsaasEnvironment.Production, "production")]
    public void Mode_ShouldFollowTheEnvironment(AsaasEnvironment environment, string mode) =>
        CreateSut(environment).Mode.Should().Be(mode);

    [Theory]
    [InlineData("PENDING", false, "pending")]
    [InlineData("AWAITING_RISK_ANALYSIS", false, "pending")]
    [InlineData("CONFIRMED", false, "confirmed")]
    [InlineData("RECEIVED", false, "confirmed")]
    [InlineData("RECEIVED_IN_CASH", false, "confirmed")]
    [InlineData("OVERDUE", false, "overdue")]
    [InlineData("REFUNDED", false, "refunded")]
    [InlineData("CHARGEBACK_REQUESTED", false, "refunded")]
    [InlineData("PENDING", true, "canceled")]
    public void ToGatewayStatus_ShouldMapAsaasStatuses(string asaas, bool deleted, string expected) =>
        AsaasMapping.ToGatewayStatus(asaas, deleted).Should().Be(expected);

    [Fact]
    public async Task EnsureCustomerAsync_ShouldReuseTheCompanyCustomerFoundByDocument()
    {
        _asaas.Setup(a => a.FindCustomersByCpfCnpjAsync("12345678000195", default)).ReturnsAsync(new List<AsaasCustomerInfo>
        {
            new() { Id = "cus_other", ExternalReference = "company:99" },
            new() { Id = "cus_mine", ExternalReference = "company:3" }
        });
        _asaas.Setup(a => a.UpdateCustomerAsync("cus_mine", It.IsAny<AsaasCustomerRequest>(), default))
            .ReturnsAsync(new AsaasCustomerInfo { Id = "cus_mine" });

        var id = await CreateSut().EnsureCustomerAsync(new GatewayCustomerRequest
        {
            CompanyId = 3, Name = "Padaria", CpfCnpj = "12345678000195", Email = "f@p.com"
        });

        id.Should().Be("cus_mine");
        _asaas.Verify(a => a.CreateCustomerAsync(It.IsAny<AsaasCustomerRequest>(), default), Times.Never);
    }

    [Fact]
    public async Task EnsureCustomerAsync_ShouldCreateWithCompanyReference_WhenNoneExists()
    {
        _asaas.Setup(a => a.FindCustomersByCpfCnpjAsync(It.IsAny<string>(), default)).ReturnsAsync(new List<AsaasCustomerInfo>());
        _asaas.Setup(a => a.CreateCustomerAsync(It.IsAny<AsaasCustomerRequest>(), default)).ReturnsAsync(new AsaasCustomerInfo { Id = "cus_new" });

        (await CreateSut().EnsureCustomerAsync(new GatewayCustomerRequest { CompanyId = 3, CpfCnpj = "1", Name = "x", Email = "e" }))
            .Should().Be("cus_new");
        _asaas.Verify(a => a.CreateCustomerAsync(It.Is<AsaasCustomerRequest>(r => r.ExternalReference == "company:3"), default));
    }

    [Fact]
    public async Task EnsureCustomerAsync_ShouldUpdateTheExistingCustomer()
    {
        _asaas.Setup(a => a.UpdateCustomerAsync("cus_1", It.IsAny<AsaasCustomerRequest>(), default))
            .ReturnsAsync(new AsaasCustomerInfo { Id = "cus_1" });

        (await CreateSut().EnsureCustomerAsync(new GatewayCustomerRequest { CompanyId = 3, ExistingCustomerId = "cus_1" }))
            .Should().Be("cus_1");
        _asaas.Verify(a => a.FindCustomersByCpfCnpjAsync(It.IsAny<string>(), default), Times.Never);
    }

    [Fact]
    public async Task CreateSubscriptionAsync_ShouldCreateWithCycleValueAndReturnTheFirstPayment()
    {
        _asaas.Setup(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), default))
            .ReturnsAsync(new AsaasSubscriptionInfo { Id = "sub_1" });
        _asaas.Setup(a => a.ListSubscriptionPaymentsAsync("sub_1", default)).ReturnsAsync(new List<AsaasPaymentInfo>
        {
            new() { Id = "pay_1", Subscription = "sub_1", Status = "PENDING", BillingType = "BOLETO", Value = 399m,
                DueDate = "2026-12-08", InvoiceUrl = "https://i", BankSlipUrl = "https://b" }
        });

        var result = await CreateSut().CreateSubscriptionAsync(new GatewaySubscriptionRequest
        {
            CompanyId = 3, CustomerId = "cus_1", Plan = "team", BillingPeriod = "yearly", AmountCents = 39900,
            Method = "boleto", NextDueDate = new DateOnly(2026, 12, 8)
        });

        result.ProviderSubscriptionId.Should().Be("sub_1");
        result.FirstPayment.Should().BeEquivalentTo(new GatewayPaymentInfo
        {
            ProviderPaymentId = "pay_1", ProviderSubscriptionId = "sub_1", Status = "pending", Method = "boleto",
            AmountCents = 39900, DueDate = new DateOnly(2026, 12, 8), InvoiceUrl = "https://i", BankSlipUrl = "https://b"
        });
        _asaas.Verify(a => a.CreateSubscriptionAsync(It.Is<AsaasSubscriptionRequest>(r =>
            r.Cycle == "YEARLY" && r.Value == 399m && r.BillingType == "BOLETO" && r.NextDueDate == "2026-12-08"
            && r.ExternalReference == "company:3" && r.Customer == "cus_1"), default));
    }

    [Fact]
    public async Task CreateSubscriptionAsync_ShouldDeleteTheSubscription_WhenThereIsNoFirstPayment()
    {
        _asaas.Setup(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), default))
            .ReturnsAsync(new AsaasSubscriptionInfo { Id = "sub_1" });
        _asaas.Setup(a => a.ListSubscriptionPaymentsAsync("sub_1", default)).ReturnsAsync(new List<AsaasPaymentInfo>());

        var act = () => CreateSut().CreateSubscriptionAsync(new GatewaySubscriptionRequest
        {
            CompanyId = 3, CustomerId = "cus_1", Plan = "team", BillingPeriod = "monthly", AmountCents = 3990, Method = "pix"
        });

        (await act.Should().ThrowAsync<PaymentGatewayFailureException>()).Which.Kind.Should().Be(PaymentGatewayFailureKind.Unavailable);
        _asaas.Verify(a => a.DeleteSubscriptionAsync("sub_1", default));
    }

    [Fact]
    public async Task BadRequestOnCustomer_ShouldBecomeRejectedOnTheField()
    {
        _asaas.Setup(a => a.FindCustomersByCpfCnpjAsync(It.IsAny<string>(), default)).ReturnsAsync(new List<AsaasCustomerInfo>());
        _asaas.Setup(a => a.CreateCustomerAsync(It.IsAny<AsaasCustomerRequest>(), default)).ThrowsAsync(
            new AsaasException("Asaas: CPF inválido.", HttpStatusCode.BadRequest, new[] { "invalid_cpfCnpj" }, description: "CPF inválido."));

        var act = () => CreateSut().EnsureCustomerAsync(new GatewayCustomerRequest { CompanyId = 3, CpfCnpj = "1" });

        var failure = (await act.Should().ThrowAsync<PaymentGatewayFailureException>()).Which;
        failure.Kind.Should().Be(PaymentGatewayFailureKind.Rejected);
        failure.Field.Should().Be("cpfCnpj");
        failure.Message.Should().Be("CPF inválido.");
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData((HttpStatusCode)429)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task OtherFailures_ShouldBecomeUnavailable(HttpStatusCode status)
    {
        _asaas.Setup(a => a.GetPaymentAsync("pay_1", default)).ThrowsAsync(new AsaasException("x", status));

        var act = () => CreateSut().GetPaymentAsync("pay_1");

        (await act.Should().ThrowAsync<PaymentGatewayFailureException>()).Which.Kind.Should().Be(PaymentGatewayFailureKind.Unavailable);
    }

    [Fact]
    public async Task GetPaymentInstructionsAsync_ShouldReturnPixPayloadAndImage()
    {
        _asaas.Setup(a => a.GetPixQrCodeAsync("pay_1", default)).ReturnsAsync(new AsaasPixQrCodeInfo
        {
            Payload = "00020126", EncodedImage = "iVBOR", ExpirationDate = "2026-12-04 23:59:59"
        });

        var instructions = await CreateSut().GetPaymentInstructionsAsync("pay_1", "pix");

        instructions.Pix!.Payload.Should().Be("00020126");
        instructions.Pix.QrCodeImage.Should().Be("data:image/png;base64,iVBOR");
        instructions.Pix.ExpiresAt.Should().Be(new DateTime(2026, 12, 4, 23, 59, 59));
        instructions.Boleto.Should().BeNull();
    }

    [Fact]
    public async Task GetPaymentInstructionsAsync_ShouldReturnBoletoLineAndPdf()
    {
        _asaas.Setup(a => a.GetBoletoAsync("pay_1", default)).ReturnsAsync(new AsaasBoletoInfo { IdentificationField = "23793.38128" });
        _asaas.Setup(a => a.GetPaymentAsync("pay_1", default)).ReturnsAsync(new AsaasPaymentInfo { Id = "pay_1", BankSlipUrl = "https://b.pdf" });

        var instructions = await CreateSut().GetPaymentInstructionsAsync("pay_1", "boleto");

        instructions.Boleto!.IdentificationField.Should().Be("23793.38128");
        instructions.Boleto.BankSlipUrl.Should().Be("https://b.pdf");
    }

    [Fact]
    public async Task ChargeRenewalAsync_ShouldReturnNull_BecauseAsaasRenewsBySubscription()
    {
        (await CreateSut().ChargeRenewalAsync(new GatewaySubscriptionRequest())).Should().BeNull();
    }

    [Fact]
    public void ToWebhookInfo_ShouldDropPersonalDataAndFlagConfirmations()
    {
        var info = AsaasMapping.ToWebhookInfo(new AsaasWebhookEvent
        {
            Id = "evt_1", Event = "PAYMENT_RECEIVED",
            Payment = new AsaasPaymentInfo { Id = "pay_1", Subscription = "sub_1", Status = "RECEIVED", Customer = "cus_1" }
        });

        info.Should().BeEquivalentTo(new PaymentWebhookInfo
        {
            ProviderEventId = "evt_1", Event = "PAYMENT_RECEIVED", ProviderPaymentId = "pay_1", ProviderSubscriptionId = "sub_1",
            Status = "confirmed", ReleasesAccess = true
        });
    }

    [Theory]
    [InlineData("PAYMENT_OVERDUE", "overdue")]
    [InlineData("PAYMENT_DELETED", "canceled")]
    [InlineData("PAYMENT_REFUNDED", "refunded")]
    [InlineData("PAYMENT_CHARGEBACK_REQUESTED", "refunded")]
    [InlineData("PAYMENT_CREDIT_CARD_CAPTURE_REFUSED", "declined")]
    [InlineData("PAYMENT_BANK_SLIP_VIEWED", null)]
    public void ToGatewayStatus_ShouldMapWebhookEvents(string webhookEvent, string? expected) =>
        AsaasMapping.ToGatewayStatus(new AsaasWebhookEvent { Id = "evt", Event = webhookEvent, Payment = new AsaasPaymentInfo { Id = "pay_1" } })
            .Should().Be(expected);
    // ---------- Callback de retorno ao Pontua (Asaas devolve o cliente após pagar na fatura) ----------

    private static GatewaySubscriptionRequest CardSubscription() => new()
    {
        CompanyId = 3, CustomerId = "cus_1", Plan = "team", BillingPeriod = "monthly", AmountCents = 3990,
        Method = GatewayCodes.METHOD_CREDIT_CARD, NextDueDate = new DateOnly(2026, 12, 8)
    };

    private void SetupSubscriptionPayments() =>
        _asaas.Setup(a => a.ListSubscriptionPaymentsAsync("sub_1", default)).ReturnsAsync(new List<AsaasPaymentInfo>
        {
            new() { Id = "pay_1", Subscription = "sub_1", Status = "PENDING", BillingType = "CREDIT_CARD", Value = 39.9m,
                DueDate = "2026-12-08", InvoiceUrl = "https://i" }
        });

    [Theory]
    [InlineData("https://pontua.site")]
    [InlineData("https://pontua.site/")]
    [InlineData(" https://pontua.site// ")]
    public async Task CreateSubscriptionAsync_ShouldSendCallbackToThePaymentReturnRoute_WhenFrontendIsHttps(string baseUrl)
    {
        var sent = new List<AsaasSubscriptionRequest>();
        _asaas.Setup(a => a.CreateSubscriptionAsync(Capture.In(sent), default)).ReturnsAsync(new AsaasSubscriptionInfo { Id = "sub_1" });
        SetupSubscriptionPayments();

        await CreateSut(frontendBaseUrl: baseUrl).CreateSubscriptionAsync(CardSubscription());

        var callback = sent.Single().Callback;
        callback.Should().NotBeNull();
        callback!.SuccessUrl.Should().Be("https://pontua.site/pagamento/retorno");
        callback.AutoRedirect.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("http://localhost:5173")]
    [InlineData("http://pontua.site")]
    [InlineData("pontua.site")]
    [InlineData("/app")]
    public async Task CreateSubscriptionAsync_ShouldOmitCallback_WhenFrontendIsNotAbsoluteHttps(string baseUrl)
    {
        var sent = new List<AsaasSubscriptionRequest>();
        _asaas.Setup(a => a.CreateSubscriptionAsync(Capture.In(sent), default)).ReturnsAsync(new AsaasSubscriptionInfo { Id = "sub_1" });
        SetupSubscriptionPayments();

        await CreateSut(frontendBaseUrl: baseUrl).CreateSubscriptionAsync(CardSubscription());

        sent.Single().Callback.Should().BeNull();
    }

    [Fact]
    public async Task CreateSubscriptionAsync_ShouldOmitCallback_WhenRedirectIsDisabled()
    {
        var sent = new List<AsaasSubscriptionRequest>();
        _asaas.Setup(a => a.CreateSubscriptionAsync(Capture.In(sent), default)).ReturnsAsync(new AsaasSubscriptionInfo { Id = "sub_1" });
        SetupSubscriptionPayments();

        await CreateSut(frontendBaseUrl: "https://pontua.site", redirectAfterPayment: false).CreateSubscriptionAsync(CardSubscription());

        sent.Single().Callback.Should().BeNull();
    }

    [Fact]
    public void BuildSuccessUrl_ShouldRejectUrlsLongerThan255Characters()
    {
        var limit = 255 - "/pagamento/retorno".Length;
        AsaasPaymentGatewayAppService.BuildSuccessUrl("https://" + new string('a', limit - "https://".Length))
            .Should().HaveLength(255);
        AsaasPaymentGatewayAppService.BuildSuccessUrl("https://" + new string('a', limit - "https://".Length + 1))
            .Should().BeNull();
    }

    [Theory]
    [InlineData("invalid_callback", null)]
    [InlineData("invalid_action", "O domínio informado na successUrl não está cadastrado nos dados comerciais.")]
    [InlineData(null, "Callback inválido.")]
    [InlineData(null, "The domain of the success URL is not registered.")]
    public async Task CreateSubscriptionAsync_ShouldRetryOnceWithoutCallback_WhenAsaasRejectsTheCallback(string? code, string? description)
    {
        var sent = new List<AsaasSubscriptionRequest>();
        _asaas.SetupSequence(a => a.CreateSubscriptionAsync(Capture.In(sent), default))
            .ThrowsAsync(new AsaasException("Asaas: recusado.", HttpStatusCode.BadRequest,
                code == null ? Array.Empty<string>() : new[] { code }, description: description))
            .ReturnsAsync(new AsaasSubscriptionInfo { Id = "sub_1" });
        SetupSubscriptionPayments();

        var result = await CreateSut(frontendBaseUrl: "https://pontua.site").CreateSubscriptionAsync(CardSubscription());

        result.ProviderSubscriptionId.Should().Be("sub_1");
        sent.Should().HaveCount(2);
        sent[0].Callback.Should().NotBeNull();
        sent[1].Callback.Should().BeNull();
        sent[1].Should().BeEquivalentTo(sent[0], o => o.Excluding(r => r.Callback));
        _logger.All.Should().Contain("callback").And.Contain("3");
        if (description != null)
            _logger.All.Should().NotContain(description, "a descrição do Asaas não vai ao log");
    }

    [Fact]
    public async Task CreateSubscriptionAsync_ShouldNotRetry_OnOtherBadRequests()
    {
        _asaas.Setup(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), default))
            .ThrowsAsync(new AsaasException("Asaas: valor inválido.", HttpStatusCode.BadRequest,
                new[] { "invalid_value" }, description: "O valor da assinatura é inválido."));

        var act = () => CreateSut(frontendBaseUrl: "https://pontua.site").CreateSubscriptionAsync(CardSubscription());

        (await act.Should().ThrowAsync<PaymentGatewayFailureException>()).Which.Kind.Should().Be(PaymentGatewayFailureKind.Rejected);
        _asaas.Verify(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), default), Times.Once);
    }

    [Fact]
    public async Task CreateSubscriptionAsync_ShouldNotRetry_WhenTheCallbackWasNotSent()
    {
        _asaas.Setup(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), default))
            .ThrowsAsync(new AsaasException("Asaas: recusado.", HttpStatusCode.BadRequest,
                new[] { "invalid_callback" }, description: "Callback inválido."));

        var act = () => CreateSut(frontendBaseUrl: "http://localhost:5173").CreateSubscriptionAsync(CardSubscription());

        (await act.Should().ThrowAsync<PaymentGatewayFailureException>()).Which.Kind.Should().Be(PaymentGatewayFailureKind.Rejected);
        _asaas.Verify(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), default), Times.Once);
    }

    [Fact]
    public async Task CreateSubscriptionAsync_ShouldRetryOnlyOnce_WhenTheRetryAlsoFails()
    {
        _asaas.Setup(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), default))
            .ThrowsAsync(new AsaasException("Asaas: recusado.", HttpStatusCode.BadRequest,
                new[] { "invalid_callback" }, description: "Callback inválido."));

        var act = () => CreateSut(frontendBaseUrl: "https://pontua.site").CreateSubscriptionAsync(CardSubscription());

        (await act.Should().ThrowAsync<PaymentGatewayFailureException>()).Which.Kind.Should().Be(PaymentGatewayFailureKind.Rejected);
        _asaas.Verify(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), default), Times.Exactly(2));
    }

    [Fact]
    public async Task CreateSubscriptionAsync_ShouldNotRetry_OnServerErrors()
    {
        _asaas.Setup(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), default))
            .ThrowsAsync(new AsaasException("Asaas: HTTP 503.", HttpStatusCode.ServiceUnavailable));

        var act = () => CreateSut(frontendBaseUrl: "https://pontua.site").CreateSubscriptionAsync(CardSubscription());

        (await act.Should().ThrowAsync<PaymentGatewayFailureException>()).Which.Kind.Should().Be(PaymentGatewayFailureKind.Unavailable);
        _asaas.Verify(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), default), Times.Once);
    }
}
