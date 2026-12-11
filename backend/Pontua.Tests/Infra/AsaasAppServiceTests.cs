using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Moq;
using Pontua.DTO.Asaas;
using Pontua.DTO.Settings;
using Pontua.Infra.AppServices;
using Pontua.Tests.Support;

namespace Pontua.Tests.Infra;

/// <summary>Cliente REST do Asaas com <see cref="HttpMessageHandler"/> falso (skill dotnet-asaas › Testes, T014).</summary>
public class AsaasAppServiceTests
{
    private const string API_KEY = "$aact_hmlg_000SECRETKEY000";
    private const string CPF = "52998224725";

    private readonly FakeHttpHandler _handler = new();
    private readonly ListLogger<AsaasAppService> _logger = new();

    private AsaasAppService CreateSut(AsaasSettings? settings = null)
    {
        settings ??= new AsaasSettings { ApiKey = API_KEY, WebhookToken = "tok" };
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(AsaasAppService.HTTP_CLIENT_NAME))
            .Returns(() => new HttpClient(_handler, disposeHandler: false) { BaseAddress = new Uri(settings.ResolveApiUrl()) });
        factory.Setup(f => f.CreateClient(AsaasAppService.DOWNLOAD_HTTP_CLIENT_NAME))
            .Returns(() => new HttpClient(_handler, disposeHandler: false));
        return new AsaasAppService(factory.Object, Options.Create(settings), _logger);
    }

    [Fact]
    public async Task CreateCustomerAsync_ShouldPostCamelCaseWithAccessTokenAndOnlyDigits()
    {
        _handler.Respond(HttpStatusCode.OK, """{ "id": "cus_1", "name": "Ana" }""");

        var customer = await CreateSut().CreateCustomerAsync(new AsaasCustomerRequest
        {
            Name = "Ana", CpfCnpj = "529.982.247-25", Email = "a@b.com", ExternalReference = "company:3"
        });

        customer.Id.Should().Be("cus_1");
        var request = _handler.Requests.Single();
        request.Method.Should().Be(HttpMethod.Post);
        request.Uri.ToString().Should().Be("https://api-sandbox.asaas.com/v3/customers");
        request.Headers.Should().ContainKey("access_token").WhoseValue.Should().Be(API_KEY);
        request.Headers.Should().NotContainKey("Authorization");
        using var json = JsonDocument.Parse(request.Body!);
        json.RootElement.GetProperty("cpfCnpj").GetString().Should().Be(CPF);
        json.RootElement.GetProperty("externalReference").GetString().Should().Be("company:3");
        json.RootElement.TryGetProperty("notificationDisabled", out _).Should().BeFalse("nulos são omitidos");
    }

    [Fact]
    public async Task Requests_ShouldUseTheProductionUrl_WhenEnvironmentIsProduction()
    {
        _handler.Respond(HttpStatusCode.OK, """{ "id": "pay_1", "status": "PENDING" }""");
        var sut = CreateSut(new AsaasSettings { Environment = AsaasEnvironment.Production, ApiKey = "$aact_prod_x", WebhookToken = "t" });

        await sut.GetPaymentAsync("pay_1");

        _handler.Requests.Single().Uri.ToString().Should().Be("https://api.asaas.com/v3/payments/pay_1");
    }

    [Fact]
    public async Task CreateSubscriptionAsync_ShouldSendSubscriptionWithoutCardData()
    {
        _handler.Respond(HttpStatusCode.OK, """{ "id": "sub_1", "status": "ACTIVE" }""");

        await CreateSut().CreateSubscriptionAsync(new AsaasSubscriptionRequest
        {
            Customer = "cus_1", BillingType = AsaasBillingType.CREDIT_CARD, Value = 39.90m, NextDueDate = "2026-12-03",
            Cycle = AsaasCycle.MONTHLY, ExternalReference = "company:3"
        });

        var body = _handler.Requests.Single().Body!;
        body.Should().Contain("\"billingType\":\"CREDIT_CARD\"").And.Contain("\"value\":39.90").And.Contain("\"cycle\":\"MONTHLY\"");
        body.Should().NotContain("creditCard\"").And.NotContain("ccv");
    }

    [Fact]
    public async Task ListSubscriptionPaymentsAsync_ShouldReadTheDataList()
    {
        _handler.Respond(HttpStatusCode.OK, """{ "hasMore": false, "totalCount": 1, "data": [ { "id": "pay_1", "status": "PENDING", "value": 39.9 } ] }""");

        var payments = await CreateSut().ListSubscriptionPaymentsAsync("sub_1");

        payments.Should().ContainSingle(p => p.Id == "pay_1" && p.Value == 39.9m);
        _handler.Requests.Single().Uri.AbsolutePath.Should().Be("/v3/subscriptions/sub_1/payments");
    }

    [Fact]
    public async Task BadRequest_ShouldBecomeAsaasExceptionWithCodes_WithoutTheProviderDescription()
    {
        _handler.Respond(HttpStatusCode.BadRequest,
            $$"""{ "errors": [ { "code": "invalid_cpfCnpj", "description": "O CPF {{CPF}} informado é inválido." } ] }""");

        var act = () => CreateSut().CreateCustomerAsync(new AsaasCustomerRequest { Name = "Ana", CpfCnpj = CPF });

        var error = (await act.Should().ThrowAsync<AsaasException>()).Which;
        error.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        error.ErrorCodes.Should().Equal("invalid_cpfCnpj");
        error.Message.Should().NotContain("informado").And.NotContain(CPF, "a descrição do provedor não vira mensagem (FR-016)");
        error.IsCardRefusal.Should().BeFalse();
        error.IsTransient.Should().BeFalse();
        _logger.All.Should().Contain("invalid_cpfCnpj").And.NotContain(CPF).And.NotContain(API_KEY);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, true, false)]
    [InlineData(HttpStatusCode.Forbidden, true, false)]
    [InlineData((HttpStatusCode)429, false, true)]
    [InlineData(HttpStatusCode.InternalServerError, false, true)]
    [InlineData(HttpStatusCode.BadGateway, false, true)]
    public async Task ErrorStatus_ShouldBeClassified(HttpStatusCode status, bool misconfigured, bool transient)
    {
        _handler.Respond(status, "");

        var act = () => CreateSut().CreateSubscriptionAsync(new AsaasSubscriptionRequest { Customer = "cus_1" });

        var error = (await act.Should().ThrowAsync<AsaasException>()).Which;
        error.IsMisconfigured.Should().Be(misconfigured);
        error.IsTransient.Should().Be(transient);
        error.Message.Should().NotContain(API_KEY);
        _logger.All.Should().NotContain(API_KEY);
    }

    [Fact]
    public async Task Timeout_ShouldBecomeTransientAsaasException()
    {
        _handler.Throw(new TaskCanceledException("timeout"));

        var act = () => CreateSut().GetPixQrCodeAsync("pay_1");

        (await act.Should().ThrowAsync<AsaasException>()).Which.IsTransient.Should().BeTrue();
    }

    [Fact]
    public async Task GetPaymentAsync_ShouldReturnNull_WhenNotFound()
    {
        _handler.Respond(HttpStatusCode.NotFound, """{ "errors": [] }""");

        (await CreateSut().GetPaymentAsync("pay_x")).Should().BeNull();
    }

    [Fact]
    public async Task DeleteSubscriptionAsync_ShouldIgnoreNotFound()
    {
        _handler.Respond(HttpStatusCode.NotFound, "");

        await CreateSut().Invoking(s => s.DeleteSubscriptionAsync("sub_x")).Should().NotThrowAsync();
        _handler.Requests.Single().Method.Should().Be(HttpMethod.Delete);
    }

    [Fact]
    public async Task EmptyApiKey_ShouldThrowWithoutCallingTheHandler()
    {
        var act = () => CreateSut(new AsaasSettings { ApiKey = "", WebhookToken = "t" }).GetPaymentAsync("pay_1");

        await act.Should().ThrowAsync<AsaasException>();
        _handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task FindCustomersByCpfCnpjAsync_ShouldSkipDeletedAndNeverLogTheDocument()
    {
        _handler.Respond(HttpStatusCode.OK,
            """{ "data": [ { "id": "cus_1", "deleted": true }, { "id": "cus_2", "externalReference": "company:3" } ] }""");

        var customers = await CreateSut().FindCustomersByCpfCnpjAsync("529.982.247-25");

        customers.Select(c => c.Id).Should().Equal("cus_2");
        _handler.Requests.Single().Uri.Query.Should().Be($"?cpfCnpj={CPF}");
        _logger.All.Should().NotContain(CPF);
    }

    [Fact]
    public async Task ServerError_ShouldLogResourceWithoutQueryString()
    {
        _handler.Respond(HttpStatusCode.InternalServerError, "");

        var act = () => CreateSut().FindCustomersByCpfCnpjAsync(CPF);

        await act.Should().ThrowAsync<AsaasException>();
        _logger.All.Should().Contain("customers").And.NotContain(CPF);
    }

    // ---------- 008: cartão no próprio Pontua ----------

    private const string CARD_NUMBER = "5162306219378829";
    private const string CCV = "318";
    private const string TOKEN = "76496073-536f-4835-80db-c45d00f33695";

    private static AsaasCreditCardInfo Card() => new()
    {
        HolderName = "MARIA S SOUZA", Number = CARD_NUMBER, ExpiryMonth = "05", ExpiryYear = "2030", Ccv = CCV
    };

    private static AsaasCreditCardHolderInfo Holder() => new()
    {
        Name = "Maria", Email = "m@p.com", CpfCnpj = CPF, PostalCode = "01310100", AddressNumber = "100", Phone = "11987654321"
    };

    [Fact]
    public async Task CreateSubscriptionAsync_ShouldSendCreditCardHolderAndRemoteIp_WithoutLoggingThem()
    {
        _handler.Respond(HttpStatusCode.OK, """{ "id": "sub_1", "status": "ACTIVE" }""");

        await CreateSut().CreateSubscriptionAsync(new AsaasSubscriptionRequest
        {
            Customer = "cus_1", BillingType = AsaasBillingType.CREDIT_CARD, Value = 39.90m, NextDueDate = "2026-12-10",
            CreditCard = Card(), CreditCardHolderInfo = Holder(), RemoteIp = "200.1.2.3"
        });

        using var json = JsonDocument.Parse(_handler.Requests.Single().Body!);
        json.RootElement.GetProperty("creditCard").GetProperty("number").GetString().Should().Be(CARD_NUMBER);
        json.RootElement.GetProperty("creditCard").GetProperty("ccv").GetString().Should().Be(CCV);
        json.RootElement.GetProperty("creditCardHolderInfo").GetProperty("postalCode").GetString().Should().Be("01310100");
        json.RootElement.GetProperty("remoteIp").GetString().Should().Be("200.1.2.3");
        json.RootElement.TryGetProperty("callback", out _).Should().BeFalse("sem fatura hospedada nem retorno");
        _logger.All.Should().NotContain(CARD_NUMBER).And.NotContain(CCV).And.NotContain(CPF);
    }

    [Fact]
    public async Task CreateSubscriptionAsync_WithCardButNoRemoteIp_ShouldThrowWithoutCallingTheHandler()
    {
        var act = () => CreateSut().CreateSubscriptionAsync(new AsaasSubscriptionRequest
        {
            Customer = "cus_1", BillingType = AsaasBillingType.CREDIT_CARD, CreditCardToken = TOKEN
        });

        await act.Should().ThrowAsync<ArgumentException>();
        _handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task CardBadRequest_ShouldBeACardRefusal_OnlyWithInvalidCreditCard()
    {
        _handler.Respond(HttpStatusCode.BadRequest,
            """{ "errors": [ { "code": "invalid_creditCard", "description": "Transação não autorizada." } ] }""");

        var act = () => CreateSut().CreateSubscriptionAsync(new AsaasSubscriptionRequest
        {
            Customer = "cus_1", BillingType = AsaasBillingType.CREDIT_CARD, CreditCard = Card(), CreditCardHolderInfo = Holder(),
            RemoteIp = "1.1.1.1"
        });

        var error = (await act.Should().ThrowAsync<AsaasException>()).Which;
        error.IsCardRefusal.Should().BeTrue();
        error.Message.Should().NotContain("Transação");
        _logger.All.Should().NotContain(CARD_NUMBER).And.NotContain(CCV).And.NotContain("Transação");
    }

    [Fact]
    public async Task TokenizeCreditCardAsync_ShouldPostToTheTokenizeEndpoint_AndNeverLogTheToken()
    {
        _handler.Respond(HttpStatusCode.OK,
            $$"""{ "creditCardNumber": "8829", "creditCardBrand": "MASTERCARD", "creditCardToken": "{{TOKEN}}" }""");

        var result = await CreateSut().TokenizeCreditCardAsync(new AsaasTokenizeCardRequest
        {
            Customer = "cus_1", CreditCard = Card(), CreditCardHolderInfo = Holder(), RemoteIp = "200.1.2.3"
        });

        result.CreditCardToken.Should().Be(TOKEN);
        result.ToString().Should().Be("***");
        var request = _handler.Requests.Single();
        request.Method.Should().Be(HttpMethod.Post);
        request.Uri.AbsolutePath.Should().Be("/v3/creditCard/tokenizeCreditCard");
        request.Body.Should().Contain("\"remoteIp\":\"200.1.2.3\"").And.Contain("\"customer\":\"cus_1\"");
        _logger.All.Should().NotContain(TOKEN).And.NotContain(CARD_NUMBER).And.NotContain(CCV);
    }

    [Fact]
    public async Task TokenizeCreditCardAsync_WithoutRemoteIp_ShouldThrowWithoutCallingTheHandler()
    {
        var act = () => CreateSut().TokenizeCreditCardAsync(new AsaasTokenizeCardRequest { Customer = "cus_1", CreditCard = Card() });

        await act.Should().ThrowAsync<ArgumentException>();
        _handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task PayWithCreditCardAsync_ShouldPostTheTokenToTheExistingPayment()
    {
        _handler.Respond(HttpStatusCode.OK, """{ "id": "pay_9", "status": "CONFIRMED", "value": 39.9 }""");

        var payment = await CreateSut().PayWithCreditCardAsync("pay_9", new AsaasCreditCardPaymentRequest
        {
            CreditCardToken = TOKEN, RemoteIp = "1.1.1.1"
        });

        payment.Status.Should().Be("CONFIRMED");
        var request = _handler.Requests.Single();
        request.Uri.AbsolutePath.Should().Be("/v3/payments/pay_9/payWithCreditCard");
        request.Body.Should().Contain("creditCardToken").And.NotContain("\"creditCard\"");
        _logger.All.Should().NotContain(TOKEN);
    }

    [Fact]
    public async Task PayWithCreditCardAsync_WithoutCardOrToken_ShouldThrowWithoutCallingTheHandler()
    {
        var act = () => CreateSut().PayWithCreditCardAsync("pay_9", new AsaasCreditCardPaymentRequest { RemoteIp = "1.1.1.1" });

        await act.Should().ThrowAsync<ArgumentException>();
        _handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateSubscriptionCreditCardAsync_ShouldPutTheCardOnTheSubscription()
    {
        _handler.Respond(HttpStatusCode.OK, """{ "id": "sub_1", "status": "ACTIVE" }""");

        await CreateSut().UpdateSubscriptionCreditCardAsync("sub_1", new AsaasCreditCardPaymentRequest
        {
            CreditCard = Card(), CreditCardHolderInfo = Holder(), RemoteIp = "1.1.1.1"
        });

        var request = _handler.Requests.Single();
        request.Method.Should().Be(HttpMethod.Put);
        request.Uri.AbsolutePath.Should().Be("/v3/subscriptions/sub_1/creditCard");
        _logger.All.Should().NotContain(CARD_NUMBER).And.NotContain(CCV);
    }

    [Fact]
    public async Task UpdateCustomerNotificationsAsync_ShouldSendOnlyNotificationDisabled()
    {
        _handler.Respond(HttpStatusCode.OK, """{ "id": "cus_1" }""");

        await CreateSut().UpdateCustomerNotificationsAsync("cus_1", true);

        var request = _handler.Requests.Single();
        request.Method.Should().Be(HttpMethod.Put);
        request.Uri.AbsolutePath.Should().Be("/v3/customers/cus_1");
        request.Body.Should().Be("{\"notificationDisabled\":true}");
    }

    [Fact]
    public async Task DownloadBankSlipAsync_ShouldReturnThePdf_WithoutSendingTheApiKey()
    {
        var pdf = "%PDF-1.4 boleto"u8.ToArray();
        _handler.RespondBytes(HttpStatusCode.OK, pdf, "application/pdf");

        var bytes = await CreateSut().DownloadBankSlipAsync("https://sandbox.asaas.com/b/pdf/abc123");

        bytes.Should().Equal(pdf);
        var request = _handler.Requests.Single();
        request.Uri.ToString().Should().Be("https://sandbox.asaas.com/b/pdf/abc123");
        request.Headers.Should().NotContainKey("access_token");
    }

    [Theory]
    [InlineData("http://sandbox.asaas.com/b/pdf/abc")]
    [InlineData("https://evil.example.com/b/pdf/abc")]
    [InlineData("https://asaas.com.evil.io/b.pdf")]
    [InlineData("")]
    public async Task DownloadBankSlipAsync_ShouldRefuseUrlsOutsideTheProvider(string url)
    {
        var act = () => CreateSut().DownloadBankSlipAsync(url);

        await act.Should().ThrowAsync<AsaasException>();
        _handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task DownloadBankSlipAsync_ShouldRefuseContentThatIsNotPdf()
    {
        _handler.RespondBytes(HttpStatusCode.OK, "<html>login</html>"u8.ToArray(), "text/html");

        var act = () => CreateSut().DownloadBankSlipAsync("https://www.asaas.com/b/pdf/abc");

        await act.Should().ThrowAsync<AsaasException>();
    }

    [Fact]
    public void CardDtos_ShouldNeverPrintCardData()
    {
        Card().ToString().Should().Be("***");
        Holder().ToString().Should().Be("***");
        new AsaasTokenizeCardRequest { CreditCard = Card() }.ToString().Should().Be("***");
        new AsaasCreditCardPaymentRequest { CreditCardToken = TOKEN }.ToString().Should().Be("***");
        new AsaasSubscriptionRequest { CreditCard = Card() }.ToString().Should().Be("***");
    }
}
