using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Moq;
using Pontua.API.Controllers;
using Pontua.Domain.Enums;
using Pontua.Domain.Interfaces;
using Pontua.DTO.Payments;
using Pontua.DTO.Settings;
using Pontua.Tests.Domain.Support;
using Pontua.Tests.Support;

namespace Pontua.Tests.API;

/// <summary>Webhook do Asaas (T014, R-05): token em tempo constante, idempotência e 200 para todo evento autenticado.</summary>
public class AsaasWebhookControllerTests
{
    private const string TOKEN = "webhook-token-de-teste";

    private readonly PlanFixture _plan = new PlanFixture().WithProvider();

    private AsaasWebhookController CreateSut(IPaymentEventService? service, string? presentedToken, string body, string configuredToken = TOKEN)
    {
        var controller = new AsaasWebhookController(service ?? _plan.Events,
            Options.Create(new AsaasSettings { WebhookToken = configuredToken }), new ListLogger<AsaasWebhookController>());
        var context = new DefaultHttpContext();
        if (presentedToken != null)
            context.Request.Headers[AsaasWebhookController.TOKEN_HEADER] = presentedToken;
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        context.Request.ContentType = "application/json";
        controller.ControllerContext = new ControllerContext { HttpContext = context };
        return controller;
    }

    private static string Event(string id, string type, string paymentId = "pay_old1", string status = "RECEIVED") =>
        $$"""
        { "id": "{{id}}", "event": "{{type}}", "dateCreated": "2026-12-03 10:00:00",
          "payment": { "id": "{{paymentId}}", "subscription": "sub_old1", "status": "{{status}}", "value": 39.9,
                       "customer": "cus_1", "externalReference": "company:3" } }
        """;

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("token-errado")]
    [InlineData("webhook-token-de-test")]
    public async Task Receive_ShouldReturn401AndNotProcess_WhenTokenIsMissingOrWrong(string? token)
    {
        var service = new Mock<IPaymentEventService>();

        var result = await CreateSut(service.Object, token, Event("evt_1", "PAYMENT_RECEIVED")).Receive(default);

        result.Should().BeOfType<UnauthorizedResult>();
        service.Verify(s => s.HandleWebhookAsync(It.IsAny<PaymentWebhookInfo>()), Times.Never);
    }

    [Fact]
    public async Task Receive_ShouldReturn401_WhenNoTokenIsConfigured()
    {
        var service = new Mock<IPaymentEventService>();

        var result = await CreateSut(service.Object, "", Event("evt_1", "PAYMENT_RECEIVED"), configuredToken: "").Receive(default);

        result.Should().BeOfType<UnauthorizedResult>();
        service.Verify(s => s.HandleWebhookAsync(It.IsAny<PaymentWebhookInfo>()), Times.Never);
    }

    [Fact]
    public async Task Receive_ShouldReturn401BeforeParsing_WhenBodyIsInvalidAndTokenIsWrong()
    {
        var result = await CreateSut(new Mock<IPaymentEventService>().Object, "x", "{ não é json").Receive(default);

        result.Should().BeOfType<UnauthorizedResult>();
    }

    [Fact]
    public async Task Receive_ShouldPassANeutralEventToTheService_AndReturn200()
    {
        var service = new Mock<IPaymentEventService>();
        PaymentWebhookInfo? received = null;
        service.Setup(s => s.HandleWebhookAsync(It.IsAny<PaymentWebhookInfo>()))
            .Callback((PaymentWebhookInfo info) => received = info).ReturnsAsync(PaymentEventOutcome.Applied);

        var result = await CreateSut(service.Object, TOKEN, Event("evt_1", "PAYMENT_RECEIVED")).Receive(default);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeEquivalentTo(new { received = true });
        received.Should().BeEquivalentTo(new PaymentWebhookInfo
        {
            ProviderEventId = "evt_1", Event = "PAYMENT_RECEIVED", ProviderPaymentId = "pay_old1",
            ProviderSubscriptionId = "sub_old1", Status = "confirmed", ReleasesAccess = true, AmountCents = 3990
        });
    }

    [Fact]
    public async Task Receive_SameEventTwice_ShouldChangeThePlanOnce()
    {
        _plan.WithProfile("cus_1");
        var payment = _plan.AddPayment();
        _plan.RemoteStatus = GatewayCodes.STATUS_CONFIRMED;

        var first = await CreateSut(null, TOKEN, Event("evt_1", "PAYMENT_RECEIVED")).Receive(default);
        var second = await CreateSut(null, TOKEN, Event("evt_1", "PAYMENT_RECEIVED")).Receive(default);

        first.Should().BeOfType<OkObjectResult>();
        second.Should().BeOfType<OkObjectResult>();
        payment.Status.Should().Be(PaymentStatus.Confirmed);
        _plan.Subscription.Plan.Should().Be(PlanCode.Team);
        _plan.Changes.Should().ContainSingle(c => c.Kind == PlanChangeKind.Upgrade && c.PaymentId == payment.PaymentId);
        _plan.WebhookEvents.Should().ContainSingle(e => e.ProviderEventId == "evt_1" && e.ProcessedAt != null);
    }

    [Fact]
    public async Task Receive_UnknownEvent_ShouldBeRecordedAndIgnored_With200()
    {
        _plan.AddPayment();

        var result = await CreateSut(null, TOKEN, Event("evt_9", "PAYMENT_BANK_SLIP_VIEWED")).Receive(default);

        result.Should().BeOfType<OkObjectResult>();
        _plan.WebhookEvents.Should().ContainSingle(e => e.ProviderEventId == "evt_9" && e.Event == "PAYMENT_BANK_SLIP_VIEWED" && e.Error == null);
        _plan.Changes.Should().BeEmpty();
        _plan.RemoteQueries.Should().Be(0);
    }

    [Fact]
    public async Task Receive_UnknownPayment_ShouldReturn200WithoutEffect()
    {
        _plan.RemoteStatus = GatewayCodes.STATUS_CONFIRMED;

        var result = await CreateSut(null, TOKEN, Event("evt_2", "PAYMENT_RECEIVED", paymentId: "pay_de_outro_sistema")).Receive(default);

        result.Should().BeOfType<OkObjectResult>();
        _plan.Changes.Should().BeEmpty();
        _plan.WebhookEvents.Should().ContainSingle(e => e.ProviderEventId == "evt_2");
    }

    [Fact]
    public async Task Receive_InvalidJsonWithValidToken_ShouldReturn200()
    {
        var result = await CreateSut(new Mock<IPaymentEventService>().Object, TOKEN, "{ não é json").Receive(default);

        result.Should().BeOfType<OkObjectResult>();
    }
}
