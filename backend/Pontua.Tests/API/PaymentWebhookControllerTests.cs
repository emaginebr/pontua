using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Pontua.API.Controllers;
using Pontua.Domain.Enums;
using Pontua.Domain.Interfaces;
using Pontua.DTO.Payments;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Tests.Domain.Support;
using Pontua.Tests.Support;

namespace Pontua.Tests.API;

/// <summary>
/// Avisos de pagamento em <c>/api/webhooks/payments</c> (008, T035; contracts/api.md › Avisos de pagamento): 401 antes
/// de ler o corpo, corpo limitado a 256 KB, sempre 200 depois de autenticado, idempotência e <c>outcome</c> do evento.
/// O formato do provedor fica no adaptador (testado em <c>Infra/AsaasWebhookAppServiceTests</c>); aqui um parser neutro.
/// </summary>
public class PaymentWebhookControllerTests
{
    private const string TOKEN = "webhook-token-de-teste";
    private const string HEADER = "x-token-de-teste";

    private readonly PlanFixture _plan = new PlanFixture().WithProvider();

    /// <summary>Porta neutra de teste: token fixo e corpo = <see cref="PaymentWebhookInfo"/> em JSON.</summary>
    private sealed class FakeWebhook : IPaymentWebhookAppService
    {
        public string Configured { get; init; } = TOKEN;
        public int Parses { get; private set; }
        public string TokenHeaderName => HEADER;
        public bool IsAuthentic(string? presentedToken) => !string.IsNullOrEmpty(Configured) && presentedToken == Configured;

        public PaymentWebhookInfo? Parse(ReadOnlySpan<byte> body)
        {
            Parses++;
            try
            {
                return JsonSerializer.Deserialize<PaymentWebhookInfo>(body);
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }

    /// <summary>Corpo que registra se foi lido.</summary>
    private sealed class TrackingStream : MemoryStream
    {
        public TrackingStream(byte[] data) : base(data) { }
        public bool WasRead { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            WasRead = true;
            return base.Read(buffer, offset, count);
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            WasRead = true;
            return base.ReadAsync(buffer, cancellationToken);
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            WasRead = true;
            return base.ReadAsync(buffer, offset, count, cancellationToken);
        }
    }

    private (PaymentWebhookController Controller, TrackingStream Body, FakeWebhook Webhook) CreateSut(
        IPaymentEventService? service, string? presentedToken, string body, string configuredToken = TOKEN, long? contentLength = null)
    {
        var webhook = new FakeWebhook { Configured = configuredToken };
        var controller = new PaymentWebhookController(service ?? _plan.Events, webhook, new ListLogger<PaymentWebhookController>());
        var context = new DefaultHttpContext();
        if (presentedToken != null)
            context.Request.Headers[HEADER] = presentedToken;
        var stream = new TrackingStream(Encoding.UTF8.GetBytes(body));
        context.Request.Body = stream;
        context.Request.ContentType = "application/json";
        context.Request.ContentLength = contentLength;
        controller.ControllerContext = new ControllerContext { HttpContext = context };
        return (controller, stream, webhook);
    }

    private static string Event(string id, string type = "PAYMENT_RECEIVED", string? paymentId = "pay_old1",
        string? status = GatewayCodes.STATUS_CONFIRMED) =>
        JsonSerializer.Serialize(new PaymentWebhookInfo
        {
            ProviderEventId = id, Event = type, ProviderPaymentId = paymentId, Status = status,
            ReleasesAccess = status == GatewayCodes.STATUS_CONFIRMED
        });

    private static void ShouldBeReceived(IActionResult result) =>
        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeEquivalentTo(new { received = true });

    // ---------- Autenticação antes do corpo ----------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("token-errado")]
    public async Task Receive_ShouldReturn401WithoutReadingTheBody_WhenTheTokenIsMissingOrWrong(string? token)
    {
        var service = new Mock<IPaymentEventService>();
        var (sut, body, webhook) = CreateSut(service.Object, token, Event("evt_1"));

        var result = await sut.Receive(default);

        result.Should().BeOfType<UnauthorizedResult>();
        body.WasRead.Should().BeFalse();
        webhook.Parses.Should().Be(0);
        service.Verify(s => s.HandleWebhookAsync(It.IsAny<PaymentWebhookInfo>()), Times.Never);
    }

    [Fact]
    public async Task Receive_ShouldReturn401_WhenNoTokenIsConfigured()
    {
        var service = new Mock<IPaymentEventService>();
        var (sut, body, _) = CreateSut(service.Object, "", Event("evt_1"), configuredToken: "");

        (await sut.Receive(default)).Should().BeOfType<UnauthorizedResult>();
        body.WasRead.Should().BeFalse();
    }

    // ---------- Corpo ----------

    [Fact]
    public async Task Receive_BodyLargerThan256KB_ShouldBeIgnoredWith200()
    {
        var service = new Mock<IPaymentEventService>();
        var large = "{\"x\":\"" + new string('a', PaymentWebhookController.MAX_BODY_BYTES) + "\"}";
        var (sut, _, webhook) = CreateSut(service.Object, TOKEN, large);

        ShouldBeReceived(await sut.Receive(default));

        webhook.Parses.Should().Be(0);
        service.Verify(s => s.HandleWebhookAsync(It.IsAny<PaymentWebhookInfo>()), Times.Never);
    }

    [Fact]
    public async Task Receive_DeclaredLengthLargerThan256KB_ShouldBeIgnoredWithoutReading()
    {
        var (sut, body, _) = CreateSut(new Mock<IPaymentEventService>().Object, TOKEN, "{}",
            contentLength: PaymentWebhookController.MAX_BODY_BYTES + 1);

        ShouldBeReceived(await sut.Receive(default));
        body.WasRead.Should().BeFalse();
    }

    [Fact]
    public async Task Receive_InvalidBody_ShouldReturn200WithoutProcessing()
    {
        var service = new Mock<IPaymentEventService>();
        var (sut, _, _) = CreateSut(service.Object, TOKEN, "{ não é json");

        ShouldBeReceived(await sut.Receive(default));
        service.Verify(s => s.HandleWebhookAsync(It.IsAny<PaymentWebhookInfo>()), Times.Never);
    }

    [Fact]
    public async Task Receive_ShouldReturn200_EvenWhenTheServiceThrows()
    {
        var service = new Mock<IPaymentEventService>();
        service.Setup(s => s.HandleWebhookAsync(It.IsAny<PaymentWebhookInfo>())).ThrowsAsync(new InvalidOperationException("falha"));
        var (sut, _, _) = CreateSut(service.Object, TOKEN, Event("evt_1"));

        ShouldBeReceived(await sut.Receive(default));
    }

    // ---------- Processamento (serviço real com a empresa em memória) ----------

    [Fact]
    public async Task Receive_SameEventTwice_ShouldChangeThePlanOnce_AndRecordDuplicate()
    {
        _plan.WithProfile("cus_1");
        var payment = _plan.AddPayment();
        _plan.RemoteStatus = GatewayCodes.STATUS_CONFIRMED;

        ShouldBeReceived(await CreateSut(null, TOKEN, Event("evt_1")).Controller.Receive(default));
        ShouldBeReceived(await CreateSut(null, TOKEN, Event("evt_1")).Controller.Receive(default));

        payment.Status.Should().Be(PaymentStatus.Confirmed);
        _plan.Subscription.Plan.Should().Be(PlanCode.Team);
        _plan.Changes.Should().ContainSingle(c => c.Kind == PlanChangeKind.Upgrade && c.PaymentId == payment.PaymentId);
        _plan.WebhookEvents.Should().ContainSingle(e => e.ProviderEventId == "evt_1" && e.Outcome == PaymentWebhookOutcome.Applied);
    }

    [Fact]
    public async Task Receive_NonPaymentEvent_ShouldBeIgnoredWithoutQueryingTheProvider()
    {
        _plan.AddPayment();

        ShouldBeReceived(await CreateSut(null, TOKEN, Event("evt_9", type: "SUBSCRIPTION_CREATED")).Controller.Receive(default));

        _plan.WebhookEvents.Should().ContainSingle(e => e.ProviderEventId == "evt_9" && e.Outcome == PaymentWebhookOutcome.Ignored);
        _plan.Changes.Should().BeEmpty();
        _plan.RemoteQueries.Should().Be(0);
    }

    [Fact]
    public async Task Receive_PaymentEventWithoutPaymentId_ShouldBeIgnored()
    {
        ShouldBeReceived(await CreateSut(null, TOKEN, Event("evt_8", paymentId: null)).Controller.Receive(default));

        _plan.WebhookEvents.Should().ContainSingle(e => e.Outcome == PaymentWebhookOutcome.Ignored);
        _plan.RemoteQueries.Should().Be(0);
    }

    [Fact]
    public async Task Receive_UnknownPayment_ShouldBeRecordedAsUnknown_With200()
    {
        _plan.RemoteStatus = GatewayCodes.STATUS_CONFIRMED;

        ShouldBeReceived(await CreateSut(null, TOKEN, Event("evt_2", paymentId: "pay_de_outro_sistema")).Controller.Receive(default));

        _plan.Changes.Should().BeEmpty();
        _plan.WebhookEvents.Should().ContainSingle(e => e.ProviderEventId == "evt_2" && e.Outcome == PaymentWebhookOutcome.UnknownPayment);
    }

    [Fact]
    public async Task Receive_AmountMismatch_ShouldBeRecorded_With200()
    {
        _plan.AddPayment();
        _plan.RemoteStatus = GatewayCodes.STATUS_CONFIRMED;
        _plan.RemoteAmountCents = 1;

        ShouldBeReceived(await CreateSut(null, TOKEN, Event("evt_3")).Controller.Receive(default));

        _plan.WebhookEvents.Should().ContainSingle(e => e.Outcome == PaymentWebhookOutcome.AmountMismatch);
        _plan.Subscription.Plan.Should().Be(PlanCode.Free);
    }

    // ---------- Rotas ----------

    [Fact]
    public void Route_ShouldBeNeutral_AndTheLegacyRouteShouldNotExist()
    {
        var routes = typeof(PaymentWebhookController).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t))
            .SelectMany(t => t.GetCustomAttributes(typeof(RouteAttribute), true).Cast<RouteAttribute>())
            .Select(r => r.Template)
            .ToList();

        routes.Should().Contain("api/webhooks/payments");
        routes.Should().NotContain(r => r.StartsWith("api/webhooks/") && r != "api/webhooks/payments",
            "a rota antiga do provedor deixou de existir (404)");
    }
}
