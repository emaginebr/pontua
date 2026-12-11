using FluentAssertions;
using Pontua.Domain.Enums;
using Pontua.Domain.Models;
using Pontua.DTO.Payments;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Domain;

/// <summary>
/// T044 (008, US4; research R-06): avisos de cobrança do próprio Pontua — nova cobrança (PIX/boleto), confirmada, vencida
/// (uma vez por cobrança) e cartão recusado — para o e-mail de cobrança e o responsável, sem duplicar, na transação do
/// ponto único, sem CPF/CNPJ nem dados de cartão.
/// </summary>
public class PaymentEmailsTests
{
    private const long COMPANY = PlanFixture.COMPANY;
    private static readonly DateTime START = PlanFixture.START;
    private static readonly DateTime END = START.AddMonths(1);

    private readonly PlanFixture _plan = new PlanFixture().WithProvider();
    private CompanySubscription Subscription => _plan.Subscription;

    public PaymentEmailsTests()
    {
        _plan.WithProfile("cus_1");
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START);
        Subscription.ProviderSubscriptionId = "sub_cur";
        Subscription.PaymentMethod = PaymentMethod.Pix;
    }

    private Payment Renewal(PaymentMethod method = PaymentMethod.Pix)
    {
        var renewal = _plan.AddPayment(kind: PaymentKind.Renewal, method: method);
        renewal.ProviderSubscriptionId = "sub_cur";
        renewal.CreatedByUserId = null;
        renewal.PeriodStart = END;
        renewal.PeriodEnd = END.AddMonths(1);
        return renewal;
    }

    [Fact]
    public async Task NewRenewalWithPix_ShouldNotifyTheBillingEmailAndTheOwner()
    {
        // Renovação gerada pela assinatura, encontrada sem o aviso de criação (mesmo registro do PAYMENT_CREATED).
        _plan.Now = END.AddDays(-5);
        _plan.SubscriptionPayments.Add(new GatewayPaymentInfo
        {
            ProviderPaymentId = "pay_ren1", ProviderSubscriptionId = "sub_cur", Status = GatewayCodes.STATUS_PENDING,
            Method = GatewayCodes.METHOD_PIX, AmountCents = 3990, DueDate = DateOnly.FromDateTime(END)
        });

        await _plan.Events.ReconcileOpenPaymentsAsync(COMPANY);

        var renewal = _plan.Payments.Single(p => p.Kind == PaymentKind.Renewal);
        _plan.Enqueued.Should().HaveCount(2);
        _plan.Enqueued.Should().OnlyContain(e => e.Type == EmailType.PaymentCreated && e.InTransaction);
        _plan.Enqueued.Select(e => e.To).Should().BeEquivalentTo(PlanFixture.OWNER_EMAIL, "financeiro@padaria.com");
        var owner = _plan.Enqueued.Single(e => e.To == PlanFixture.OWNER_EMAIL);
        owner.Values["firstName"].Should().Be("Ana");
        owner.Values["methodLabel"].Should().Be("PIX");
        owner.Values["planName"].Should().Be("Equipe mensal");
        owner.DedupeKey.Should().Be($"payment-created:{renewal.PaymentId}:owner");
        _plan.Enqueued.Single(e => e.To == "financeiro@padaria.com").Values.Should().NotContainKey("firstName");
    }

    [Fact]
    public async Task SameAddress_ShouldNotBeNotifiedTwice()
    {
        _plan.Profile!.Email = PlanFixture.OWNER_EMAIL.ToUpperInvariant();
        var renewal = Renewal();
        _plan.Now = END.AddDays(1);

        await _plan.ApplyRemoteAsync(renewal.ProviderPaymentId!, GatewayCodes.STATUS_OVERDUE);

        _plan.Enqueued.Should().ContainSingle(e => e.Type == EmailType.PaymentOverdue && e.To == PlanFixture.OWNER_EMAIL);
    }

    [Fact]
    public async Task Overdue_ShouldBeSentOncePerPayment()
    {
        var renewal = Renewal();
        _plan.Now = END.AddDays(1);

        await _plan.ApplyRemoteAsync(renewal.ProviderPaymentId!, GatewayCodes.STATUS_OVERDUE);
        await _plan.ApplyRemoteAsync(renewal.ProviderPaymentId!, GatewayCodes.STATUS_OVERDUE);
        _plan.Now = END.AddDays(3);
        await _plan.Service.GetSummaryAsync(COMPANY); // bloqueio preguiçoso já aplicado: nada novo

        _plan.Enqueued.Where(e => e.Type == EmailType.PaymentOverdue).Should().HaveCount(2, "um por destinatário");
        Subscription.IsBlocked.Should().BeTrue();
    }

    [Fact]
    public async Task Overdue_WithoutBlock_ShouldSendNothing()
    {
        // Renovação da assinatura anterior (trocada): vence, mas a empresa não é bloqueada — o aviso diria
        // "uso suspenso" sem ser verdade.
        var renewal = Renewal();
        renewal.ProviderSubscriptionId = "sub_old";
        _plan.Now = END.AddDays(1);

        await _plan.ApplyRemoteAsync(renewal.ProviderPaymentId!, GatewayCodes.STATUS_OVERDUE);

        renewal.Status.Should().Be(PaymentStatus.Overdue);
        Subscription.IsBlocked.Should().BeFalse();
        _plan.Enqueued.Should().NotContain(e => e.Type == EmailType.PaymentOverdue);
    }

    [Fact]
    public async Task Overdue_WhenTheCompanyIsAlreadyBlocked_ShouldSendNothing()
    {
        Subscription.BlockedAt = END.AddDays(-1);
        var renewal = Renewal();
        _plan.Now = END.AddDays(1);

        await _plan.ApplyRemoteAsync(renewal.ProviderPaymentId!, GatewayCodes.STATUS_OVERDUE);

        renewal.Status.Should().Be(PaymentStatus.Overdue);
        _plan.Enqueued.Should().NotContain(e => e.Type == EmailType.PaymentOverdue);
    }

    [Fact]
    public async Task LazyBlock_ShouldSendTheOverdueNotice_WhenTheWebhookWasLost()
    {
        Renewal();
        _plan.RemoteStatus = null; // provedor não responde sobre a cobrança
        _plan.Now = END.AddDays(3);

        await _plan.Service.GetSummaryAsync(COMPANY);

        Subscription.IsBlocked.Should().BeTrue();
        _plan.Enqueued.Should().Contain(e => e.Type == EmailType.PaymentOverdue);
    }

    [Fact]
    public async Task Confirmed_ShouldSendThePaidPeriod()
    {
        var renewal = Renewal();
        _plan.Now = END.AddHours(1);

        await _plan.ApplyRemoteAsync(renewal.ProviderPaymentId!, GatewayCodes.STATUS_CONFIRMED);

        var email = _plan.Enqueued.First(e => e.Type == EmailType.PaymentConfirmed);
        email.Values["validUntil"].Should().Be("02/02/2027");
        email.Values["amount"].Should().Be("R$ 39,90");
    }

    [Fact]
    public async Task CardRefusedOnRenewal_ShouldNotifyOnce()
    {
        var renewal = Renewal(PaymentMethod.CreditCard);
        _plan.Now = END;

        await _plan.ApplyRemoteAsync(renewal.ProviderPaymentId!, GatewayCodes.STATUS_DECLINED);
        await _plan.ApplyRemoteAsync(renewal.ProviderPaymentId!, GatewayCodes.STATUS_DECLINED);

        _plan.Enqueued.Where(e => e.Type == EmailType.PaymentRefused).Should().HaveCount(2, "um por destinatário");
    }

    [Fact]
    public async Task Values_ShouldNotCarryDocumentCardOrProviderIds()
    {
        var renewal = Renewal(PaymentMethod.CreditCard);
        renewal.CardLast4 = "4242";
        _plan.Now = END.AddDays(1);

        await _plan.ApplyRemoteAsync(renewal.ProviderPaymentId!, GatewayCodes.STATUS_OVERDUE);

        var values = _plan.Enqueued.SelectMany(e => e.Values.Values).ToList();
        values.Should().NotBeEmpty();
        values.Should().NotContain(v => v.Contains(PlanFixture.VALID_CNPJ) || v.Contains("4242") || v.Contains("pay_")
            || v.Contains("sub_") || v.Contains("cus_") || v.Contains("asaas", StringComparison.OrdinalIgnoreCase));
    }
}
