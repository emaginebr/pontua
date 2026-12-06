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
    public async Task CreateSubscriptionAsync_ShouldSendCallbackInCamelCase_WhenPresent()
    {
        _handler.Respond(HttpStatusCode.OK, """{ "id": "sub_1", "status": "ACTIVE" }""");

        await CreateSut().CreateSubscriptionAsync(new AsaasSubscriptionRequest
        {
            Customer = "cus_1", BillingType = AsaasBillingType.CREDIT_CARD, Value = 39.90m, NextDueDate = "2026-12-03",
            Callback = new AsaasCallbackInfo { SuccessUrl = "https://pontua.site/pagamento/retorno", AutoRedirect = true }
        });

        using var json = JsonDocument.Parse(_handler.Requests.Single().Body!);
        var callback = json.RootElement.GetProperty("callback");
        callback.GetProperty("successUrl").GetString().Should().Be("https://pontua.site/pagamento/retorno");
        callback.GetProperty("autoRedirect").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task CreateSubscriptionAsync_ShouldOmitCallback_WhenNull()
    {
        _handler.Respond(HttpStatusCode.OK, """{ "id": "sub_1", "status": "ACTIVE" }""");

        await CreateSut().CreateSubscriptionAsync(new AsaasSubscriptionRequest { Customer = "cus_1", Value = 39.90m, NextDueDate = "2026-12-03" });

        using var json = JsonDocument.Parse(_handler.Requests.Single().Body!);
        json.RootElement.TryGetProperty("callback", out _).Should().BeFalse("nulos são omitidos");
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
    public async Task BadRequest_ShouldBecomeAsaasExceptionWithCodesAndDescription_WithoutLoggingTheDescription()
    {
        _handler.Respond(HttpStatusCode.BadRequest,
            $$"""{ "errors": [ { "code": "invalid_cpfCnpj", "description": "O CPF {{CPF}} informado é inválido." } ] }""");

        var act = () => CreateSut().CreateCustomerAsync(new AsaasCustomerRequest { Name = "Ana", CpfCnpj = CPF });

        var error = (await act.Should().ThrowAsync<AsaasException>()).Which;
        error.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        error.ErrorCodes.Should().Equal("invalid_cpfCnpj");
        error.Description.Should().Contain("inválido");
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
}
