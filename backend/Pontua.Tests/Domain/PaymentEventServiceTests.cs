using FluentAssertions;
using Pontua.Domain.Enums;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.DTO.Payments;
using Moq;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Domain;

/// <summary>
/// Webhook e reconciliação das tentativas de troca (005, US1 / T018; data-model.md › Transições) e o ponto único da 008
/// (T034, R-04): releitura no provedor, conferência de valor, <c>applied_at</c> atômico e <c>outcome</c> do evento.
/// </summary>
public class PaymentEventServiceTests
{
    private const long OWNER = PlanFixture.OWNER_USER;
    private static readonly DateTime START = PlanFixture.START;

    private readonly PlanFixture _plan = new PlanFixture().WithProvider();
    private PaymentEventService Sut => _plan.Events;
    private CompanySubscription Subscription => _plan.Subscription;

    private static PaymentWebhookInfo Webhook(string eventId, string status, string paymentId = "pay_old1", string type = "PAYMENT_RECEIVED") => new()
    {
        ProviderEventId = eventId,
        Event = type,
        ProviderPaymentId = paymentId,
        Status = status,
        ReleasesAccess = status == GatewayCodes.STATUS_CONFIRMED
    };

    // ---------- Confirmação ----------

    [Fact]
    public async Task Confirmation_OfContract_ShouldActivateThePlanFromTheConfirmation()
    {
        var payment = _plan.AddPayment(plan: PlanCode.Team, period: BillingPeriod.Yearly, method: PaymentMethod.Boleto);
        _plan.Now = START.AddHours(5);

        var outcome = await _plan.ApplyRemoteAsync("pay_old1", GatewayCodes.STATUS_CONFIRMED);

        outcome.Should().Be(PaymentEventOutcome.Applied);
        Subscription.Plan.Should().Be(PlanCode.Team);
        Subscription.BillingPeriod.Should().Be(BillingPeriod.Yearly);
        Subscription.CurrentPeriodStart.Should().Be(START.AddHours(5));
        Subscription.CurrentPeriodEnd.Should().Be(START.AddHours(5).AddMonths(12));
        Subscription.ProviderSubscriptionId.Should().Be("sub_old1");
        Subscription.PaymentMethod.Should().Be(PaymentMethod.Boleto);
        payment.Status.Should().Be(PaymentStatus.Confirmed);
        payment.ConfirmedAt.Should().Be(START.AddHours(5));
        payment.PeriodStart.Should().Be(START.AddHours(5));
        _plan.Changes.Should().ContainSingle(c => c.Kind == PlanChangeKind.Upgrade && c.FromPlan == PlanCode.Free
            && c.ToPlan == PlanCode.Team && c.PaymentId == payment.PaymentId && c.PaymentResult == PaymentResult.Approved
            && c.ChangedByUserId == OWNER && c.AmountCents == 39900 && c.PaymentReference == "pay_old1");
        _plan.CanceledSubscriptions.Should().BeEmpty("não havia assinatura anterior");
    }

    [Fact]
    public async Task Confirmation_OfChange_ShouldCancelTheOldSubscription_AndClearTheSchedule()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START.AddDays(-10)).Scheduled(PlanCode.Free);
        Subscription.ProviderSubscriptionId = "sub_prev";
        _plan.AddPayment(kind: PaymentKind.Change, plan: PlanCode.Business);

        await _plan.ApplyRemoteAsync("pay_old1", GatewayCodes.STATUS_CONFIRMED);

        Subscription.Plan.Should().Be(PlanCode.Business);
        Subscription.HasScheduledChange.Should().BeFalse();
        _plan.CanceledSubscriptions.Should().Equal("sub_prev");
    }

    [Fact]
    public async Task Confirmation_OfMonthlyToYearly_ShouldBePeriodChange()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START.AddDays(-10));
        _plan.AddPayment(kind: PaymentKind.Change, plan: PlanCode.Team, period: BillingPeriod.Yearly);

        await _plan.ApplyRemoteAsync("pay_old1", GatewayCodes.STATUS_CONFIRMED);

        _plan.Changes.Should().ContainSingle(c => c.Kind == PlanChangeKind.PeriodChange && c.ToBillingPeriod == BillingPeriod.Yearly);
    }

    [Fact]
    public async Task SameEventTwice_ShouldChangeThePlanOnce()
    {
        _plan.AddPayment();
        _plan.RemoteStatus = GatewayCodes.STATUS_CONFIRMED;

        var first = await Sut.HandleWebhookAsync(Webhook("evt_1", GatewayCodes.STATUS_CONFIRMED));
        var second = await Sut.HandleWebhookAsync(Webhook("evt_1", GatewayCodes.STATUS_CONFIRMED));

        first.Should().Be(PaymentEventOutcome.Applied);
        second.Should().Be(PaymentEventOutcome.Duplicate);
        _plan.Changes.Should().ContainSingle();
        _plan.WebhookEvents.Should().ContainSingle();
    }

    [Fact]
    public async Task DifferentEventsForTheSameConfirmation_ShouldChangeThePlanOnce()
    {
        // PAYMENT_CONFIRMED e depois PAYMENT_RECEIVED da mesma cobrança de cartão.
        _plan.AddPayment(method: PaymentMethod.CreditCard);
        _plan.RemoteStatus = GatewayCodes.STATUS_CONFIRMED;

        await Sut.HandleWebhookAsync(Webhook("evt_1", GatewayCodes.STATUS_CONFIRMED, type: "PAYMENT_CONFIRMED"));
        var second = await Sut.HandleWebhookAsync(Webhook("evt_2", GatewayCodes.STATUS_CONFIRMED));

        second.Should().Be(PaymentEventOutcome.NoEffect);
        _plan.Changes.Should().ContainSingle();
        _plan.WebhookEvents.Should().HaveCount(2);
    }

    // ---------- Encerramento da tentativa ----------

    [Theory]
    [InlineData(GatewayCodes.STATUS_OVERDUE, PaymentStatus.Canceled, PaymentEventService.OVERDUE_REASON)]
    [InlineData(GatewayCodes.STATUS_CANCELED, PaymentStatus.Canceled, PaymentEventService.CANCELED_REASON)]
    [InlineData(GatewayCodes.STATUS_DECLINED, PaymentStatus.Declined, PaymentEventService.DECLINED_REASON)]
    public async Task ExpiredCanceledOrDeclinedAttempt_ShouldCancelTheNewSubscription_WithoutChangingThePlan(
        string status, PaymentStatus expected, string reason)
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START.AddDays(-3));
        Subscription.ProviderSubscriptionId = "sub_prev";
        var payment = _plan.AddPayment(kind: PaymentKind.Change, plan: PlanCode.Business);

        var outcome = await _plan.ApplyRemoteAsync("pay_old1", status);

        outcome.Should().Be(PaymentEventOutcome.Applied);
        payment.Status.Should().Be(expected);
        payment.FailureReason.Should().Be(reason);
        payment.CanceledAt.Should().Be(START);
        Subscription.Plan.Should().Be(PlanCode.Team);
        Subscription.ProviderSubscriptionId.Should().Be("sub_prev", "a assinatura antiga segue intacta");
        _plan.CanceledSubscriptions.Should().Equal("sub_old1");
        _plan.Changes.Should().BeEmpty();
    }

    [Fact]
    public async Task PaidAfterCanceled_ShouldBeRefunded_AndThePlanNotChange()
    {
        var payment = _plan.AddPayment(status: PaymentStatus.Canceled);

        var outcome = await _plan.ApplyRemoteAsync("pay_old1", GatewayCodes.STATUS_CONFIRMED);

        outcome.Should().Be(PaymentEventOutcome.Applied);
        payment.Status.Should().Be(PaymentStatus.Refunded);
        payment.RefundedAt.Should().Be(START);
        _plan.Refunds.Should().Equal("pay_old1");
        Subscription.Plan.Should().Be(PlanCode.Free);
        _plan.Changes.Should().BeEmpty();
    }

    [Fact]
    public async Task PaidAfterCanceled_Twice_ShouldRefundOnce()
    {
        _plan.AddPayment(status: PaymentStatus.Canceled);

        await _plan.ApplyRemoteAsync("pay_old1", GatewayCodes.STATUS_CONFIRMED);
        (await _plan.ApplyRemoteAsync("pay_old1", GatewayCodes.STATUS_CONFIRMED)).Should().Be(PaymentEventOutcome.NoEffect);

        _plan.Refunds.Should().ContainSingle();
    }

    [Theory]
    [InlineData(PaymentStatus.Confirmed, GatewayCodes.STATUS_CANCELED)]
    [InlineData(PaymentStatus.Confirmed, GatewayCodes.STATUS_OVERDUE)]
    [InlineData(PaymentStatus.Refunded, GatewayCodes.STATUS_CONFIRMED)]
    [InlineData(PaymentStatus.Canceled, GatewayCodes.STATUS_OVERDUE)]
    [InlineData(PaymentStatus.Pending, GatewayCodes.STATUS_PENDING)]
    public async Task FinalOrSameStatus_ShouldHaveNoEffect(PaymentStatus current, string incoming)
    {
        var payment = _plan.AddPayment(status: current);

        (await _plan.ApplyRemoteAsync("pay_old1", incoming)).Should().Be(PaymentEventOutcome.NoEffect);

        payment.Status.Should().Be(current);
        _plan.CanceledSubscriptions.Should().BeEmpty();
        _plan.Refunds.Should().BeEmpty();
    }

    [Fact]
    public async Task UnknownPayment_ShouldBeReportedAsUnknown()
    {
        (await _plan.ApplyRemoteAsync("pay_desconhecida", GatewayCodes.STATUS_CONFIRMED)).Should().Be(PaymentEventOutcome.UnknownPayment);
        _plan.Locks.Should().Be(0);
    }

    // ---------- 008: ponto único (R-04, T034) ----------

    [Fact]
    public async Task Apply_ShouldRereadTheProvider_AndIgnoreTheCallerStatus()
    {
        var payment = _plan.AddPayment();
        _plan.RemoteStatus = GatewayCodes.STATUS_PENDING;

        (await Sut.ApplyAsync("pay_old1")).Should().Be(PaymentEventOutcome.NoEffect);

        _plan.RemoteQueries.Should().Be(1);
        payment.Status.Should().Be(PaymentStatus.Pending);
        payment.LastSyncedAt.Should().Be(START);
    }

    [Fact]
    public async Task Apply_ShouldHaveNoEffect_WhenAppliedAtWasAlreadyMarked()
    {
        // Outra aplicação (webhook, polling ou conciliação) marcou applied_at primeiro.
        var payment = _plan.AddPayment();
        payment.AppliedAt = START.AddSeconds(-1);

        var outcome = await _plan.ApplyRemoteAsync("pay_old1", GatewayCodes.STATUS_CONFIRMED);

        outcome.Should().Be(PaymentEventOutcome.NoEffect);
        _plan.MarkAppliedCalls.Should().Be(1);
        Subscription.Plan.Should().Be(PlanCode.Free);
        _plan.Changes.Should().BeEmpty();
    }

    [Fact]
    public async Task Apply_ShouldMarkAppliedAt_WhenActivating()
    {
        var payment = _plan.AddPayment();

        await _plan.ApplyRemoteAsync("pay_old1", GatewayCodes.STATUS_CONFIRMED);

        payment.AppliedAt.Should().Be(START);
        payment.Status.Should().Be(PaymentStatus.Confirmed);
    }

    [Fact]
    public async Task Apply_WithADifferentAmount_ShouldPutThePaymentInReview_WithoutReleasingThePlan()
    {
        var payment = _plan.AddPayment();
        _plan.RemoteAmountCents = payment.AmountCents - 1;

        var outcome = await _plan.ApplyRemoteAsync("pay_old1", GatewayCodes.STATUS_CONFIRMED);

        outcome.Should().Be(PaymentEventOutcome.AmountMismatch);
        payment.Status.Should().Be(PaymentStatus.Review);
        payment.FailureReason.Should().Be(PaymentEventService.REVIEW_REASON);
        payment.AppliedAt.Should().BeNull();
        Subscription.Plan.Should().Be(PlanCode.Free);
        _plan.Changes.Should().BeEmpty();
        _plan.MarkAppliedCalls.Should().Be(0);
    }

    [Fact]
    public async Task Apply_RenewalWithADifferentAmount_ShouldNotUnblock()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START.AddMonths(-1).AddDays(-3));
        Subscription.ProviderSubscriptionId = "sub_old1";
        Subscription.BlockedAt = START.AddDays(-1);
        var renewal = _plan.AddPayment(kind: PaymentKind.Renewal, status: PaymentStatus.Overdue);
        renewal.PeriodStart = Subscription.CurrentPeriodEnd;
        _plan.RemoteAmountCents = 100;

        (await _plan.ApplyRemoteAsync("pay_old1", GatewayCodes.STATUS_CONFIRMED)).Should().Be(PaymentEventOutcome.AmountMismatch);

        renewal.Status.Should().Be(PaymentStatus.Review);
        Subscription.IsBlocked.Should().BeTrue();
    }

    [Fact]
    public async Task Apply_ShouldReturnNoEffect_WhenTheProviderIsDown()
    {
        var payment = _plan.AddPayment();
        _plan.RemoteFails = true;

        (await Sut.ApplyAsync("pay_old1")).Should().Be(PaymentEventOutcome.NoEffect);

        payment.Status.Should().Be(PaymentStatus.Pending);
        _plan.Locks.Should().Be(0);
    }

    [Fact]
    public async Task Apply_ShouldTreatAPaymentMissingAtTheProviderAsCanceled()
    {
        var payment = _plan.AddPayment();
        _plan.RemoteStatus = null;

        (await Sut.ApplyAsync("pay_old1")).Should().Be(PaymentEventOutcome.Applied);

        payment.Status.Should().Be(PaymentStatus.Canceled);
    }

    [Fact]
    public async Task Webhook_CardRefusedWhileTheProviderStillSaysPending_ShouldDeclineTheAttempt()
    {
        // CAPTURE_REFUSED / REPROVED_BY_RISK_ANALYSIS: a recusa só vem no evento.
        var payment = _plan.AddPayment(method: PaymentMethod.CreditCard);
        _plan.RemoteStatus = GatewayCodes.STATUS_PENDING;

        var outcome = await Sut.HandleWebhookAsync(Webhook("evt_1", GatewayCodes.STATUS_DECLINED, type: "PAYMENT_CREDIT_CARD_CAPTURE_REFUSED"));

        outcome.Should().Be(PaymentEventOutcome.Applied);
        payment.Status.Should().Be(PaymentStatus.Declined);
        Subscription.Plan.Should().Be(PlanCode.Free);
    }

    [Fact]
    public async Task Webhook_RefusedEvent_ShouldNotOverrideAConfirmationAtTheProvider()
    {
        var payment = _plan.AddPayment(method: PaymentMethod.CreditCard);
        _plan.RemoteStatus = GatewayCodes.STATUS_CONFIRMED;

        await Sut.HandleWebhookAsync(Webhook("evt_1", GatewayCodes.STATUS_DECLINED, type: "PAYMENT_REPROVED_BY_RISK_ANALYSIS"));

        payment.Status.Should().Be(PaymentStatus.Confirmed);
        Subscription.Plan.Should().Be(PlanCode.Team);
    }

    [Theory]
    [InlineData(GatewayCodes.STATUS_CONFIRMED, PaymentWebhookOutcome.Applied)]
    [InlineData(GatewayCodes.STATUS_PENDING, PaymentWebhookOutcome.Ignored)]
    public async Task Webhook_ShouldRecordTheOutcome(string remote, PaymentWebhookOutcome expected)
    {
        _plan.AddPayment();
        _plan.RemoteStatus = remote;

        await Sut.HandleWebhookAsync(Webhook("evt_1", GatewayCodes.STATUS_CONFIRMED));

        _plan.WebhookEvents.Should().ContainSingle(e => e.Outcome == expected);
    }

    [Fact]
    public async Task Webhook_ShouldRecordAmountMismatch()
    {
        var payment = _plan.AddPayment();
        _plan.RemoteStatus = GatewayCodes.STATUS_CONFIRMED;
        _plan.RemoteAmountCents = 1;

        (await Sut.HandleWebhookAsync(Webhook("evt_1", GatewayCodes.STATUS_CONFIRMED))).Should().Be(PaymentEventOutcome.AmountMismatch);

        _plan.WebhookEvents.Should().ContainSingle(e => e.Outcome == PaymentWebhookOutcome.AmountMismatch);
        payment.Status.Should().Be(PaymentStatus.Review);
    }

    [Fact]
    public async Task Webhook_UnknownPayment_ShouldBeRecordedAsUnknown()
    {
        _plan.RemoteStatus = GatewayCodes.STATUS_CONFIRMED;

        (await Sut.HandleWebhookAsync(Webhook("evt_1", GatewayCodes.STATUS_CONFIRMED, paymentId: "pay_de_outro_sistema")))
            .Should().Be(PaymentEventOutcome.UnknownPayment);

        _plan.WebhookEvents.Should().ContainSingle(e => e.Outcome == PaymentWebhookOutcome.UnknownPayment);
    }

    [Fact]
    public async Task Webhook_NonPaymentEvent_ShouldBeIgnoredWithoutQueryingTheProvider()
    {
        _plan.AddPayment();

        (await Sut.HandleWebhookAsync(Webhook("evt_1", GatewayCodes.STATUS_CONFIRMED, type: "SUBSCRIPTION_UPDATED")))
            .Should().Be(PaymentEventOutcome.Ignored);

        _plan.RemoteQueries.Should().Be(0);
        _plan.WebhookEvents.Should().ContainSingle(e => e.Outcome == PaymentWebhookOutcome.Ignored);
    }

    [Fact]
    public async Task Webhook_UnexpectedError_ShouldBeRecordedAndNotThrow()
    {
        _plan.AddPayment();
        _plan.RemoteStatus = GatewayCodes.STATUS_CONFIRMED;
        _plan.Billing.Setup(r => r.TryMarkAppliedAsync(It.IsAny<long>(), It.IsAny<DateTime>()))
            .ThrowsAsync(new InvalidOperationException("banco fora"));

        var outcome = await Sut.HandleWebhookAsync(Webhook("evt_1", GatewayCodes.STATUS_CONFIRMED));

        outcome.Should().Be(PaymentEventOutcome.Failed);
        Subscription.Plan.Should().Be(PlanCode.Free);
        _plan.WebhookEvents.Should().ContainSingle(e => e.Outcome == PaymentWebhookOutcome.Error
            && e.Error == PaymentEventService.UNEXPECTED_ERROR);
    }

    [Fact]
    public async Task ReconcileOpenPayments_ShouldCreateTheRenewalWithoutWebhook()
    {
        // Renovação gerada pela assinatura sem o aviso de criação: encontrada na listagem da assinatura.
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START.AddMonths(-1).AddDays(5));
        Subscription.ProviderSubscriptionId = "sub_prev";
        Subscription.PaymentMethod = PaymentMethod.Pix;
        _plan.SubscriptionPayments.Add(new GatewayPaymentInfo
        {
            ProviderPaymentId = "pay_ren1", ProviderSubscriptionId = "sub_prev", Status = GatewayCodes.STATUS_PENDING,
            Method = GatewayCodes.METHOD_PIX, AmountCents = 3990, DueDate = DateOnly.FromDateTime(Subscription.CurrentPeriodEnd!.Value)
        });

        await Sut.ReconcileOpenPaymentsAsync(PlanFixture.COMPANY);

        _plan.Payments.Should().ContainSingle(p => p.Kind == PaymentKind.Renewal && p.ProviderPaymentId == "pay_ren1");
    }

    // ---------- Webhook: não confiar só no corpo ----------

    [Fact]
    public async Task Webhook_ShouldNotActivate_WhenTheProviderSaysItIsStillPending()
    {
        var payment = _plan.AddPayment();
        _plan.RemoteStatus = GatewayCodes.STATUS_PENDING;

        var outcome = await Sut.HandleWebhookAsync(Webhook("evt_1", GatewayCodes.STATUS_CONFIRMED));

        outcome.Should().Be(PaymentEventOutcome.NoEffect);
        payment.Status.Should().Be(PaymentStatus.Pending);
        Subscription.Plan.Should().Be(PlanCode.Free);
    }

    [Fact]
    public async Task Webhook_ShouldRecordAnErrorAndNotActivate_WhenTheProviderCannotConfirm()
    {
        _plan.AddPayment();
        _plan.RemoteFails = true;

        var outcome = await Sut.HandleWebhookAsync(Webhook("evt_1", GatewayCodes.STATUS_CONFIRMED));

        outcome.Should().Be(PaymentEventOutcome.Failed);
        Subscription.Plan.Should().Be(PlanCode.Free);
        _plan.WebhookEvents.Should().ContainSingle(e => e.Error == PaymentEventService.UNVERIFIED_ERROR && e.ProcessedAt != null);
    }

    [Fact]
    public async Task Webhook_ShouldUseTheEventStatus_ForNonReleasingEvents_WhenTheProviderIsDown()
    {
        var payment = _plan.AddPayment();
        _plan.RemoteFails = true;

        await Sut.HandleWebhookAsync(Webhook("evt_1", GatewayCodes.STATUS_OVERDUE, type: "PAYMENT_OVERDUE"));

        payment.Status.Should().Be(PaymentStatus.Canceled);
    }

    [Fact]
    public async Task Webhook_ShouldTreatMissingProviderPaymentAsCanceled()
    {
        var payment = _plan.AddPayment();
        _plan.RemoteStatus = null;

        await Sut.HandleWebhookAsync(Webhook("evt_1", GatewayCodes.STATUS_CANCELED, type: "PAYMENT_DELETED"));

        payment.Status.Should().Be(PaymentStatus.Canceled);
    }

    [Fact]
    public async Task Webhook_WithoutStatus_ShouldBeRecordedWithoutQueryingTheProvider()
    {
        (await Sut.HandleWebhookAsync(new PaymentWebhookInfo { ProviderEventId = "evt_1", Event = "PAYMENT_BANK_SLIP_VIEWED" }))
            .Should().Be(PaymentEventOutcome.Ignored);

        _plan.RemoteQueries.Should().Be(0);
        _plan.WebhookEvents.Should().ContainSingle(e => e.ProcessedAt != null);
    }

    [Fact]
    public async Task Webhook_WithoutEventId_ShouldBeIgnoredWithoutRecording()
    {
        (await Sut.HandleWebhookAsync(new PaymentWebhookInfo { Event = "PAYMENT_RECEIVED" })).Should().Be(PaymentEventOutcome.Ignored);
        _plan.WebhookEvents.Should().BeEmpty();
    }

    // ---------- Reconciliação (R-05) ----------

    [Fact]
    public async Task Reconcile_ShouldApplyTheSameEffect_AndMarkTheSync()
    {
        var payment = _plan.AddPayment(lastSyncedAt: START.AddSeconds(-30));
        _plan.RemoteStatus = GatewayCodes.STATUS_CONFIRMED;

        var outcome = await Sut.ReconcileAsync(payment);

        outcome.Should().Be(PaymentEventOutcome.Applied);
        Subscription.Plan.Should().Be(PlanCode.Team);
        payment.LastSyncedAt.Should().Be(START);
        _plan.Changes.Should().ContainSingle(c => c.Kind == PlanChangeKind.Upgrade);
    }

    [Fact]
    public async Task Reconcile_ShouldRespectThe30SecondsInterval()
    {
        var payment = _plan.AddPayment(lastSyncedAt: START.AddSeconds(-29));
        _plan.RemoteStatus = GatewayCodes.STATUS_CONFIRMED;

        (await Sut.ReconcileAsync(payment)).Should().Be(PaymentEventOutcome.NoEffect);

        _plan.RemoteQueries.Should().Be(0);
        Subscription.Plan.Should().Be(PlanCode.Free);
    }

    [Fact]
    public async Task Reconcile_ShouldMarkTheSync_EvenWithoutChange()
    {
        var payment = _plan.AddPayment(lastSyncedAt: null);

        (await Sut.ReconcileAsync(payment)).Should().Be(PaymentEventOutcome.NoEffect);

        payment.LastSyncedAt.Should().Be(START);
        _plan.RemoteQueries.Should().Be(1);
    }

    [Fact]
    public async Task Reconcile_ShouldNotThrow_WhenTheProviderIsDown()
    {
        var payment = _plan.AddPayment();
        _plan.RemoteFails = true;

        (await Sut.ReconcileAsync(payment)).Should().Be(PaymentEventOutcome.NoEffect);
        payment.Status.Should().Be(PaymentStatus.Pending);
    }

    [Fact]
    public async Task ReconcileOpenPayments_ShouldReportWhetherSomethingWasApplied()
    {
        _plan.AddPayment();
        _plan.RemoteStatus = GatewayCodes.STATUS_CONFIRMED;

        (await Sut.ReconcileOpenPaymentsAsync(PlanFixture.COMPANY)).Should().BeTrue();
        (await Sut.ReconcileOpenPaymentsAsync(PlanFixture.COMPANY)).Should().BeFalse();
    }

    [Fact]
    public async Task WebhookThenReconcile_ShouldChangeThePlanOnce()
    {
        var payment = _plan.AddPayment();
        _plan.RemoteStatus = GatewayCodes.STATUS_CONFIRMED;

        await Sut.HandleWebhookAsync(Webhook("evt_1", GatewayCodes.STATUS_CONFIRMED));
        payment.LastSyncedAt = START.AddMinutes(-1);
        await Sut.ReconcileAsync(payment);

        _plan.Changes.Should().ContainSingle();
    }
}
