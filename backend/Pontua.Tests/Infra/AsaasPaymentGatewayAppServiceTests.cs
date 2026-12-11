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

    private const string CARD_NUMBER = "5162306219378829";
    private const string CCV = "318";
    private const string TOKEN = "tok_SECRET_123";

    private AsaasPaymentGatewayAppService CreateSut(AsaasEnvironment environment = AsaasEnvironment.Sandbox) =>
        new(_asaas.Object, Options.Create(new AsaasSettings { Environment = environment }), _logger);

    private static GatewayCardPayment TypedCard() => new()
    {
        CreditCard = new GatewayCreditCard { HolderName = "MARIA S SOUZA", Number = CARD_NUMBER, ExpiryMonth = "5", ExpiryYear = "30", Ccv = CCV },
        Holder = new GatewayCardHolder
        {
            Name = "Maria", Email = "m@p.com", CpfCnpj = "529.982.247-25", PostalCode = "01310-100", AddressNumber = "100",
            Phone = "(11) 98765-4321"
        },
        RemoteIp = "200.1.2.3"
    };

    private static GatewaySubscriptionRequest CardSubscription(GatewayCardPayment? card = null) => new()
    {
        CompanyId = 3, CustomerId = "cus_1", Plan = "team", BillingPeriod = "monthly", AmountCents = 3990,
        Method = "creditCard", NextDueDate = new DateOnly(2026, 12, 10), Card = card ?? TypedCard()
    };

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
            AmountCents = 39900, DueDate = new DateOnly(2026, 12, 8)
        }, "URLs do provedor não saem do adaptador");
        result.Outcome.Should().Be(GatewayCardOutcome.Pending);
        _asaas.Verify(a => a.CreateSubscriptionAsync(It.Is<AsaasSubscriptionRequest>(r =>
            r.Cycle == "YEARLY" && r.Value == 399m && r.BillingType == "BOLETO" && r.NextDueDate == "2026-12-08"
            && r.ExternalReference == "company:3" && r.Customer == "cus_1" && !r.HasCard && r.RemoteIp == null), default));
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
            new AsaasException("Asaas: dados recusados (HTTP 400).", HttpStatusCode.BadRequest, new[] { "invalid_cpfCnpj" }));

        var act = () => CreateSut().EnsureCustomerAsync(new GatewayCustomerRequest { CompanyId = 3, CpfCnpj = "1" });

        var failure = (await act.Should().ThrowAsync<PaymentGatewayFailureException>()).Which;
        failure.Kind.Should().Be(PaymentGatewayFailureKind.Rejected);
        failure.Field.Should().Be("cpfCnpj");
        failure.Message.Should().Be(AsaasPaymentGatewayAppService.REJECTED_MESSAGE, "nunca a descrição do provedor");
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
    public async Task GetPaymentInstructionsAsync_ShouldReturnBoletoLineWithoutProviderUrl()
    {
        _asaas.Setup(a => a.GetBoletoAsync("pay_1", default)).ReturnsAsync(new AsaasBoletoInfo { IdentificationField = "23793.38128" });

        var instructions = await CreateSut().GetPaymentInstructionsAsync("pay_1", "boleto");

        instructions.Boleto!.IdentificationField.Should().Be("23793.38128");
        _asaas.Verify(a => a.GetPaymentAsync(It.IsAny<string>(), default), Times.Never);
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
    // ---------- 008: cliente sem notificações do provedor ----------

    [Fact]
    public async Task EnsureCustomerAsync_ShouldDisableProviderNotifications()
    {
        _asaas.Setup(a => a.FindCustomersByCpfCnpjAsync(It.IsAny<string>(), default)).ReturnsAsync(new List<AsaasCustomerInfo>());
        _asaas.Setup(a => a.CreateCustomerAsync(It.IsAny<AsaasCustomerRequest>(), default)).ReturnsAsync(new AsaasCustomerInfo { Id = "cus_new" });

        await CreateSut().EnsureCustomerAsync(new GatewayCustomerRequest { CompanyId = 3, CpfCnpj = "1", Name = "x", Email = "e" });

        _asaas.Verify(a => a.CreateCustomerAsync(It.Is<AsaasCustomerRequest>(r => r.NotificationDisabled == true), default));
    }

    [Fact]
    public async Task DisableCustomerNotificationsAsync_ShouldSendOnlyTheFlag()
    {
        _asaas.Setup(a => a.UpdateCustomerNotificationsAsync("cus_1", true, default)).ReturnsAsync(new AsaasCustomerInfo { Id = "cus_1" });

        await CreateSut().DisableCustomerNotificationsAsync("cus_1");

        _asaas.Verify(a => a.UpdateCustomerNotificationsAsync("cus_1", true, default));
    }

    // ---------- 008: cartão na criação da assinatura ----------

    [Fact]
    public async Task CreateSubscriptionAsync_WithCard_ShouldSendCardHolderAndRemoteIp_AndApprove()
    {
        AsaasSubscriptionRequest? sent = null;
        _asaas.Setup(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), default))
            .Callback((AsaasSubscriptionRequest r, CancellationToken _) => sent = r)
            .ReturnsAsync(new AsaasSubscriptionInfo { Id = "sub_1" });
        _asaas.Setup(a => a.ListSubscriptionPaymentsAsync("sub_1", default)).ReturnsAsync(new List<AsaasPaymentInfo>
        {
            new() { Id = "pay_1", Status = "CONFIRMED", BillingType = "CREDIT_CARD", Value = 39.9m, DueDate = "2026-12-10",
                CreditCard = new AsaasCreditCardResult { CreditCardBrand = "mastercard", CreditCardNumber = "8829", CreditCardToken = TOKEN } }
        });

        var result = await CreateSut().CreateSubscriptionAsync(CardSubscription());

        result.Outcome.Should().Be(GatewayCardOutcome.Approved);
        result.FirstPayment.CardBrand.Should().Be("MASTERCARD");
        result.FirstPayment.CardLast4.Should().Be("8829");
        sent!.BillingType.Should().Be("CREDIT_CARD");
        sent.RemoteIp.Should().Be("200.1.2.3");
        sent.CreditCard!.Number.Should().Be(CARD_NUMBER);
        sent.CreditCard.ExpiryMonth.Should().Be("05");
        sent.CreditCard.ExpiryYear.Should().Be("2030");
        sent.CreditCardHolderInfo!.CpfCnpj.Should().Be("52998224725");
        sent.CreditCardHolderInfo.PostalCode.Should().Be("01310100");
        sent.CreditCardHolderInfo.Phone.Should().Be("11987654321");
        sent.CreditCardToken.Should().BeNull();
        _logger.All.Should().NotContain(CARD_NUMBER).And.NotContain(CCV).And.NotContain(TOKEN);
    }

    [Fact]
    public async Task CreateSubscriptionAsync_WithSavedToken_ShouldSendOnlyTheToken()
    {
        AsaasSubscriptionRequest? sent = null;
        _asaas.Setup(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), default))
            .Callback((AsaasSubscriptionRequest r, CancellationToken _) => sent = r)
            .ReturnsAsync(new AsaasSubscriptionInfo { Id = "sub_1" });
        _asaas.Setup(a => a.ListSubscriptionPaymentsAsync("sub_1", default)).ReturnsAsync(new List<AsaasPaymentInfo>
        {
            new() { Id = "pay_1", Status = "AWAITING_RISK_ANALYSIS", BillingType = "CREDIT_CARD", Value = 39.9m, DueDate = "2026-12-10" }
        });

        var result = await CreateSut().CreateSubscriptionAsync(CardSubscription(new GatewayCardPayment { Token = TOKEN, RemoteIp = "1.1.1.1" }));

        result.Outcome.Should().Be(GatewayCardOutcome.Pending, "em análise de risco");
        sent!.CreditCardToken.Should().Be(TOKEN);
        sent.CreditCard.Should().BeNull();
        sent.CreditCardHolderInfo.Should().BeNull();
        sent.ToString().Should().Be("***");
    }

    [Theory]
    [InlineData("invalid_creditCard", GatewayCardOutcome.Refused)]
    [InlineData("invalid_creditCardHolderInfo", GatewayCardOutcome.Invalid)]
    [InlineData(null, GatewayCardOutcome.Invalid)]
    public async Task CreateSubscriptionAsync_WithCard_ShouldDistinguishRefusalFromInvalidData_WithoutRetrying(string? code,
        GatewayCardOutcome expected)
    {
        _asaas.Setup(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), default)).ThrowsAsync(
            new AsaasException("Asaas: dados recusados (HTTP 400).", HttpStatusCode.BadRequest, code == null ? null : new[] { code }));

        var result = await CreateSut().CreateSubscriptionAsync(CardSubscription());

        result.Outcome.Should().Be(expected);
        result.ProviderSubscriptionId.Should().BeEmpty("a assinatura não foi criada");
        result.FirstPayment.Status.Should().Be("declined");
        _asaas.Verify(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), default), Times.Once);
        _asaas.Verify(a => a.ListSubscriptionPaymentsAsync(It.IsAny<string>(), default), Times.Never);
    }

    [Fact]
    public async Task CreateSubscriptionAsync_WithCard_ShouldBeUnavailable_OnServerErrors()
    {
        _asaas.Setup(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), default))
            .ThrowsAsync(new AsaasException("x", HttpStatusCode.BadGateway));

        var act = () => CreateSut().CreateSubscriptionAsync(CardSubscription());

        (await act.Should().ThrowAsync<PaymentGatewayFailureException>()).Which.Kind.Should().Be(PaymentGatewayFailureKind.Unavailable);
    }

    // ---------- 008: pagar cobrança, trocar cartão, tokenizar ----------

    [Theory]
    [InlineData("CONFIRMED", GatewayCardOutcome.Approved)]
    [InlineData("RECEIVED", GatewayCardOutcome.Approved)]
    [InlineData("AWAITING_RISK_ANALYSIS", GatewayCardOutcome.Pending)]
    public async Task PayWithCardAsync_ShouldMapTheResultingStatus(string status, GatewayCardOutcome expected)
    {
        _asaas.Setup(a => a.PayWithCreditCardAsync("pay_1", It.IsAny<AsaasCreditCardPaymentRequest>(), default))
            .ReturnsAsync(new AsaasPaymentInfo { Id = "pay_1", Status = status, BillingType = "CREDIT_CARD", Value = 39.9m,
                CreditCard = new AsaasCreditCardResult { CreditCardBrand = "VISA", CreditCardNumber = "4242" } });

        var result = await CreateSut().PayWithCardAsync("pay_1", TypedCard());

        result.Outcome.Should().Be(expected);
        result.CardBrand.Should().Be("VISA");
        result.CardLast4.Should().Be("4242");
        result.Payment!.ProviderPaymentId.Should().Be("pay_1");
    }

    [Fact]
    public async Task PayWithCardAsync_ShouldReturnRefused_OnCardRefusal()
    {
        _asaas.Setup(a => a.PayWithCreditCardAsync("pay_1", It.IsAny<AsaasCreditCardPaymentRequest>(), default))
            .ThrowsAsync(new AsaasException("x", HttpStatusCode.BadRequest, new[] { "invalid_creditCard" }));

        (await CreateSut().PayWithCardAsync("pay_1", TypedCard())).Outcome.Should().Be(GatewayCardOutcome.Refused);
    }

    [Fact]
    public async Task UpdateSubscriptionCardAsync_ShouldSendTheCardAndReturnBrand()
    {
        AsaasCreditCardPaymentRequest? sent = null;
        _asaas.Setup(a => a.UpdateSubscriptionCreditCardAsync("sub_1", It.IsAny<AsaasCreditCardPaymentRequest>(), default))
            .Callback((string _, AsaasCreditCardPaymentRequest r, CancellationToken _) => sent = r)
            .ReturnsAsync(new AsaasSubscriptionInfo
            {
                Id = "sub_1", CreditCard = new AsaasCreditCardResult { CreditCardBrand = "visa", CreditCardNumber = "4242" }
            });

        var result = await CreateSut().UpdateSubscriptionCardAsync("sub_1", TypedCard());

        result.Outcome.Should().Be(GatewayCardOutcome.Approved);
        result.CardBrand.Should().Be("VISA");
        sent!.RemoteIp.Should().Be("200.1.2.3");
        sent.CreditCard!.Number.Should().Be(CARD_NUMBER);
    }

    [Fact]
    public async Task TokenizeCardAsync_ShouldReturnTokenBrandAndLast4()
    {
        _asaas.Setup(a => a.TokenizeCreditCardAsync(It.IsAny<AsaasTokenizeCardRequest>(), default))
            .ReturnsAsync(new AsaasCreditCardResult { CreditCardToken = TOKEN, CreditCardBrand = "mastercard", CreditCardNumber = "8829" });

        var token = await CreateSut().TokenizeCardAsync(new GatewayTokenizeRequest
        {
            CustomerId = "cus_1", CreditCard = TypedCard().CreditCard!, Holder = TypedCard().Holder!, RemoteIp = "1.1.1.1"
        });

        token.Token.Should().Be(TOKEN);
        token.CardBrand.Should().Be("MASTERCARD");
        token.CardLast4.Should().Be("8829");
        token.ToString().Should().Be("***");
        _asaas.Verify(a => a.TokenizeCreditCardAsync(It.Is<AsaasTokenizeCardRequest>(r =>
            r.Customer == "cus_1" && r.RemoteIp == "1.1.1.1" && r.CreditCard.Number == CARD_NUMBER), default));
    }

    // ---------- 008: PDF do boleto por proxy ----------

    [Fact]
    public async Task GetBankSlipPdfAsync_ShouldDownloadTheBoletoPdf()
    {
        var pdf = "%PDF-1.4"u8.ToArray();
        _asaas.Setup(a => a.GetPaymentAsync("pay_1", default))
            .ReturnsAsync(new AsaasPaymentInfo { Id = "pay_1", BillingType = "BOLETO", BankSlipUrl = "https://sandbox.asaas.com/b/pdf/1" });
        _asaas.Setup(a => a.DownloadBankSlipAsync("https://sandbox.asaas.com/b/pdf/1", default)).ReturnsAsync(pdf);

        (await CreateSut().GetBankSlipPdfAsync("pay_1")).Should().Equal(pdf);
    }

    [Theory]
    [InlineData("PIX", "https://sandbox.asaas.com/b/pdf/1")]
    [InlineData("BOLETO", null)]
    public async Task GetBankSlipPdfAsync_ShouldReturnNull_WhenNotABoletoWithPdf(string billingType, string? url)
    {
        _asaas.Setup(a => a.GetPaymentAsync("pay_1", default))
            .ReturnsAsync(new AsaasPaymentInfo { Id = "pay_1", BillingType = billingType, BankSlipUrl = url });

        (await CreateSut().GetBankSlipPdfAsync("pay_1")).Should().BeNull();
        _asaas.Verify(a => a.DownloadBankSlipAsync(It.IsAny<string>(), default), Times.Never);
    }
}
