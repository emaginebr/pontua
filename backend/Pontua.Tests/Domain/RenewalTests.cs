using FluentAssertions;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.DTO.Payments;
using Pontua.DTO.Plans;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Domain;

/// <summary>
/// Renovação pela assinatura recorrente e downgrades refletidos no provedor (005, US2 / T027; R-03, R-10). Provedor
/// real com a porta mockada (<c>sandbox</c>).
/// </summary>
public class RenewalTests
{
    private const long COMPANY = PlanFixture.COMPANY;
    private const long OWNER = PlanFixture.OWNER_USER;
    private static readonly DateTime START = PlanFixture.START;
    private static readonly DateTime END = START.AddMonths(1); // 2027-01-02 15:00 UTC = 12:00 em São Paulo

    private readonly PlanFixture _plan = new PlanFixture().WithProvider();
    private CompanySubscription Subscription => _plan.Subscription;

    private PlanFixture OnPaid(PlanCode plan = PlanCode.Team, BillingPeriod period = BillingPeriod.Monthly)
    {
        _plan.OnPlan(plan, period, START);
        Subscription.ProviderSubscriptionId = "sub_cur";
        Subscription.PaymentMethod = PaymentMethod.Pix;
        return _plan;
    }

    private Payment AddRenewal(PaymentStatus status = PaymentStatus.Pending, PlanCode plan = PlanCode.Team)
    {
        var renewal = _plan.AddPayment(kind: PaymentKind.Renewal, status: status, plan: plan);
        renewal.ProviderSubscriptionId = "sub_cur";
        renewal.CreatedByUserId = null;
        renewal.PeriodStart = END;
        renewal.PeriodEnd = END.AddMonths(1);
        if (status == PaymentStatus.Confirmed)
            renewal.ConfirmedAt = _plan.Now;
        return renewal;
    }

    private Task<PaymentEventOutcome> Created(string paymentId = "pay_r1", string subscriptionId = "sub_cur") =>
        _plan.Events.HandleWebhookAsync(new PaymentWebhookInfo
        {
            ProviderEventId = $"evt_{paymentId}", Event = "PAYMENT_CREATED", ProviderPaymentId = paymentId,
            ProviderSubscriptionId = subscriptionId, Status = GatewayCodes.STATUS_PENDING
        });

    // ---------- PAYMENT_CREATED de renovação ----------

    [Fact]
    public async Task PaymentCreated_OfTheCurrentSubscription_ShouldRegisterThePendingRenewal()
    {
        OnPaid();
        _plan.Now = END.AddDays(-10);

        (await Created()).Should().Be(PaymentEventOutcome.Applied);

        var renewal = _plan.Payments.Single();
        renewal.Should().Match<Payment>(p => p.Kind == PaymentKind.Renewal && p.Status == PaymentStatus.Pending
            && p.Plan == PlanCode.Team && p.BillingPeriod == BillingPeriod.Monthly && p.AmountCents == 3990
            && p.Method == PaymentMethod.Pix && p.ProviderPaymentId == "pay_r1" && p.ProviderSubscriptionId == "sub_cur"
            && p.PeriodStart == END && p.PeriodEnd == END.AddMonths(1) && p.CreatedByUserId == null);
        var overview = await _plan.Service.GetOverviewAsync(COMPANY, OWNER);
        overview.PendingPayment!.Kind.Should().Be("renewal");
        overview.PendingPayment.PeriodStart.Should().Be(new DateOnly(2027, 1, 2));
        Subscription.Plan.Should().Be(PlanCode.Team);
    }

    [Fact]
    public async Task PaymentCreated_OfAnotherSubscription_ShouldBeUnknown()
    {
        OnPaid();

        // 008: cobrança de assinatura desconhecida → unknown_payment (contracts/api.md › Avisos de pagamento).
        (await Created(subscriptionId: "sub_antiga")).Should().Be(PaymentEventOutcome.UnknownPayment);

        _plan.Payments.Should().BeEmpty();
    }

    [Fact]
    public async Task PaymentCreated_ForTheScheduledPaidPlan_ShouldChargeTheDestination()
    {
        OnPaid(PlanCode.Business).Scheduled(PlanCode.Team, BillingPeriod.Yearly);

        await Created();

        _plan.Payments.Single().Should().Match<Payment>(p => p.Plan == PlanCode.Team && p.BillingPeriod == BillingPeriod.Yearly
            && p.AmountCents == 39900 && p.PeriodEnd == END.AddMonths(12));
    }

    [Fact]
    public async Task PaymentCreated_WithFreeScheduled_ShouldCancelTheRenewalAtOnce()
    {
        OnPaid().Scheduled(PlanCode.Free);

        await Created();

        var renewal = _plan.Payments.Single();
        renewal.Status.Should().Be(PaymentStatus.Canceled);
        _plan.CanceledPayments.Should().Equal("pay_r1");
    }

    // ---------- Confirmação ----------

    [Fact]
    public async Task Confirmation_AfterTheEnd_ShouldStartTheNewPeriodAtThePreviousEnd_AndAlignTheProvider()
    {
        OnPaid();
        var renewal = AddRenewal();
        _plan.Now = END.AddDays(1);

        await _plan.ApplyRemoteAsync(renewal.ProviderPaymentId!, GatewayCodes.STATUS_CONFIRMED);

        Subscription.CurrentPeriodStart.Should().Be(END, "pagamento atrasado não estende a vigência");
        Subscription.CurrentPeriodEnd.Should().Be(END.AddMonths(1));
        renewal.Status.Should().Be(PaymentStatus.Confirmed);
        _plan.Changes.Should().ContainSingle(c => c.Kind == PlanChangeKind.Renewal && c.PaymentId == renewal.PaymentId
            && c.PaymentResult == PaymentResult.Approved && c.ChangedByUserId == null && c.AmountCents == 3990);
        _plan.SubscriptionUpdates.Should().ContainSingle(u => u.SubscriptionId == "sub_cur"
            && u.Update.NextDueDate == new DateOnly(2027, 2, 2));
    }

    [Fact]
    public async Task Confirmation_BeforeTheEnd_ShouldBeAppliedOnlyAtTheTurnover()
    {
        OnPaid();
        var renewal = AddRenewal();
        _plan.Now = END.AddDays(-3);

        await _plan.ApplyRemoteAsync(renewal.ProviderPaymentId!, GatewayCodes.STATUS_CONFIRMED);

        renewal.Status.Should().Be(PaymentStatus.Confirmed);
        Subscription.CurrentPeriodStart.Should().Be(START, "a vigência atual segue até o fim");
        _plan.Changes.Should().BeEmpty();

        _plan.Now = END.AddHours(1);
        await _plan.Service.GetSummaryAsync(COMPANY);

        Subscription.CurrentPeriodStart.Should().Be(END);
        _plan.Changes.Should().ContainSingle(c => c.Kind == PlanChangeKind.Renewal && c.CreatedAt == END);
        Subscription.IsBlocked.Should().BeFalse();
    }

    [Fact]
    public async Task Confirmation_OfTheScheduledPaidPlan_ShouldApplyTheDowngrade()
    {
        OnPaid(PlanCode.Business).Scheduled(PlanCode.Team, BillingPeriod.Monthly);
        var renewal = AddRenewal(plan: PlanCode.Team);
        _plan.Now = END.AddHours(2);

        await _plan.ApplyRemoteAsync(renewal.ProviderPaymentId!, GatewayCodes.STATUS_CONFIRMED);

        Subscription.Plan.Should().Be(PlanCode.Team);
        Subscription.HasScheduledChange.Should().BeFalse();
        _plan.Changes.Should().ContainSingle(c => c.Kind == PlanChangeKind.DowngradeApplied && c.FromPlan == PlanCode.Business
            && c.ToPlan == PlanCode.Team && c.PaymentId == renewal.PaymentId);
    }

    [Fact]
    public async Task DeclinedCardOnRenewal_ShouldKeepItPending_BecauseTheProviderRetries()
    {
        OnPaid();
        var renewal = AddRenewal();

        await _plan.ApplyRemoteAsync(renewal.ProviderPaymentId!, GatewayCodes.STATUS_DECLINED);

        renewal.Status.Should().Be(PaymentStatus.Pending);
        renewal.FailureReason.Should().Be(Pontua.Domain.Services.PaymentEventService.RENEWAL_DECLINED_REASON);
        Subscription.IsBlocked.Should().BeFalse();
    }

    // ---------- Virada sem cobrança ----------

    [Fact]
    public async Task Turnover_WithProvider_ShouldNotCharge_AndApplyScheduledFreeCancellingTheSubscription()
    {
        OnPaid().Scheduled(PlanCode.Free);
        var renewal = AddRenewal();
        _plan.Now = END.AddMinutes(5);

        var summary = await _plan.Service.GetSummaryAsync(COMPANY);

        summary.Code.Should().Be("free");
        Subscription.ProviderSubscriptionId.Should().BeNull();
        Subscription.CurrentPeriodStart.Should().Be(END);
        _plan.Charges.Should().BeEmpty();
        _plan.CanceledSubscriptions.Should().Equal("sub_cur");
        renewal.Status.Should().Be(PaymentStatus.Canceled);
        _plan.CanceledPayments.Should().Equal(renewal.ProviderPaymentId);
        _plan.Changes.Should().ContainSingle(c => c.Kind == PlanChangeKind.DowngradeApplied && c.ToPlan == PlanCode.Free);
    }

    // ---------- Renovação sem webhook (reconciliação) ----------

    [Fact]
    public async Task Reconciliation_ShouldFindTheRenewalInTheProvider_NearTheEnd()
    {
        OnPaid();
        _plan.Now = END.AddDays(-5);
        _plan.SubscriptionPayments.Add(new GatewayPaymentInfo
        {
            ProviderPaymentId = "pay_old_contract", ProviderSubscriptionId = "sub_cur", Status = GatewayCodes.STATUS_CONFIRMED
        });
        _plan.AddPayment(status: PaymentStatus.Confirmed).ProviderPaymentId = "pay_old_contract";
        _plan.SubscriptionPayments.Add(new GatewayPaymentInfo
        {
            ProviderPaymentId = "pay_r9", ProviderSubscriptionId = "sub_cur", Status = GatewayCodes.STATUS_PENDING,
            AmountCents = 3990, DueDate = new DateOnly(2027, 1, 2), Method = "pix"
        });

        (await _plan.Events.ReconcileOpenPaymentsAsync(COMPANY)).Should().BeTrue();
        await _plan.Events.ReconcileOpenPaymentsAsync(COMPANY);

        _plan.Payments.Should().ContainSingle(p => p.Kind == PaymentKind.Renewal && p.ProviderPaymentId == "pay_r9"
            && p.ListAmountCents == 3990 && p.DueDate == new DateOnly(2027, 1, 2));
        _plan.SubscriptionPaymentQueries.Should().Be(1, "com a renovação conhecida não consulta de novo");
    }

    [Fact]
    public async Task Reconciliation_ShouldNotQueryTheProvider_FarFromTheEnd()
    {
        OnPaid();
        _plan.Now = END.AddDays(-20);

        (await _plan.Events.ReconcileOpenPaymentsAsync(COMPANY)).Should().BeFalse();

        _plan.SubscriptionPaymentQueries.Should().Be(0);
    }

    // ---------- Downgrade agendado ajusta a assinatura (R-03) ----------

    [Fact]
    public async Task ScheduleToPaidPlan_ShouldUpdateValueAndCycle_AndCancelShouldRestore()
    {
        OnPaid(PlanCode.Unlimited, BillingPeriod.Yearly);

        await _plan.Service.ChangeAsync(COMPANY, OWNER, new PlanChangeInsertInfo { Plan = "team", BillingPeriod = "monthly" });
        await _plan.Service.CancelScheduledAsync(COMPANY, OWNER);

        _plan.SubscriptionUpdates.Select(u => (u.SubscriptionId, u.Update.AmountCents, u.Update.BillingPeriod, u.Update.ClearEndDate))
            .Should().Equal(("sub_cur", 3990, "monthly", true), ("sub_cur", 224900, "yearly", true));
        Subscription.HasScheduledChange.Should().BeFalse();
        _plan.Changes.Select(c => c.Kind).Should().Equal(PlanChangeKind.DowngradeScheduled, PlanChangeKind.DowngradeCanceled);
    }

    [Fact]
    public async Task ScheduleToFree_ShouldSetEndDate_AndCancelTheRenewalOfTheNextPeriod()
    {
        OnPaid();
        var renewal = AddRenewal();

        await _plan.Service.ChangeAsync(COMPANY, OWNER, new PlanChangeInsertInfo { Plan = "free" });

        _plan.SubscriptionUpdates.Should().ContainSingle(u => u.Update.EndDate == new DateOnly(2027, 1, 2) && !u.Update.ClearEndDate);
        renewal.Status.Should().Be(PaymentStatus.Canceled);
        _plan.CanceledPayments.Should().Equal(renewal.ProviderPaymentId);
    }

    [Fact]
    public async Task Schedule_ShouldReturn503AndScheduleNothing_WhenTheProviderFails()
    {
        OnPaid(PlanCode.Business);
        _plan.UpdateFails = true;

        var act = () => _plan.Service.ChangeAsync(COMPANY, OWNER, new PlanChangeInsertInfo { Plan = "team", BillingPeriod = "monthly" });

        await act.Should().ThrowAsync<PaymentUnavailableException>();
        Subscription.HasScheduledChange.Should().BeFalse();
        _plan.Changes.Should().BeEmpty();
    }

    [Fact]
    public async Task Schedule_ShouldNotTouchTheProvider_WhenTheCompanyDoesNotFit()
    {
        OnPaid(PlanCode.Business);
        _plan.Teams = 9;

        var act = () => _plan.Service.ChangeAsync(COMPANY, OWNER, new PlanChangeInsertInfo { Plan = "team", BillingPeriod = "monthly" });

        await act.Should().ThrowAsync<PlanLimitException>();
        _plan.SubscriptionUpdates.Should().BeEmpty();
    }

    // ---------- R-10: pagas herdadas do simulado ----------

    [Fact]
    public async Task Inherited_ShouldFlagRenewalPaymentRequired_OnlyInTheLast7Days()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START);
        Subscription.ProviderSubscriptionId = "sim-sub-1";

        _plan.Now = END.AddDays(-8);
        (await _plan.Service.GetOverviewAsync(COMPANY, OWNER)).Subscription.RenewalPaymentRequired.Should().BeFalse();
        _plan.Now = END.AddDays(-6);
        (await _plan.Service.GetOverviewAsync(COMPANY, OWNER)).Subscription.RenewalPaymentRequired.Should().BeTrue();
    }

    [Fact]
    public async Task Inherited_SamePlanChange_ShouldCreateTheSubscriptionDueAtTheEnd_AndRenewFromTheEnd()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START);
        _plan.WithProfile("cus_1");
        _plan.Now = END.AddDays(-5);

        var result = await _plan.Service.ChangeAsync(COMPANY, OWNER,
            new PlanChangeInsertInfo { Plan = "team", BillingPeriod = "monthly", PaymentMethod = "boleto" });

        result.Result.Should().Be("pending");
        result.Payment!.Kind.Should().Be("renewal");
        _plan.Charges.Single().NextDueDate.Should().Be(new DateOnly(2027, 1, 2), "alinhado ao fim da vigência (decisão 6)");
        Subscription.ProviderSubscriptionId.Should().Be("sub_1");
        Subscription.PaymentMethod.Should().Be(PaymentMethod.Boleto);

        _plan.Now = END.AddDays(1);
        await _plan.ApplyRemoteAsync("pay_1", GatewayCodes.STATUS_CONFIRMED);

        Subscription.CurrentPeriodStart.Should().Be(END);
        _plan.Changes.Should().ContainSingle(c => c.Kind == PlanChangeKind.Renewal);
    }

    [Fact]
    public async Task Inherited_SamePlanChange_OutsideTheWindow_ShouldBeSamePlan()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START);
        _plan.WithProfile("cus_1");

        var act = () => _plan.Service.ChangeAsync(COMPANY, OWNER,
            new PlanChangeInsertInfo { Plan = "team", BillingPeriod = "monthly", PaymentMethod = "pix" });

        await act.Should().ThrowAsync<ValidationException>().WithMessage("Este já é o seu plano.");
    }

    // ---------- Meio das renovações (PUT plan/payment-method) ----------

    [Fact]
    public async Task ChangePaymentMethod_ShouldUpdateTheSubscriptionAndOpenRenewals()
    {
        OnPaid();
        var renewal = AddRenewal();

        await _plan.Service.ChangePaymentMethodAsync(COMPANY, OWNER, new PaymentMethodInsertInfo { PaymentMethod = "boleto" });

        Subscription.PaymentMethod.Should().Be(PaymentMethod.Boleto);
        renewal.Method.Should().Be(PaymentMethod.Boleto);
        _plan.SubscriptionUpdates.Should().ContainSingle(u => u.SubscriptionId == "sub_cur" && u.Update.Method == "boleto"
            && u.Update.UpdatePendingPayments);
    }

    [Theory]
    [InlineData(null, "Informe o meio de pagamento: pix, boleto ou creditCard.")]
    [InlineData("cheque", "Meio de pagamento inválido. Use pix, boleto ou creditCard.")]
    public async Task ChangePaymentMethod_ShouldValidate(string? method, string message)
    {
        OnPaid();

        var act = () => _plan.Service.ChangePaymentMethodAsync(COMPANY, OWNER, new PaymentMethodInsertInfo { PaymentMethod = method });

        (await act.Should().ThrowAsync<ValidationException>()).Which.Errors.Should()
            .ContainSingle(e => e.Field == "paymentMethod" && e.Message == message);
    }

    [Fact]
    public async Task ChangePaymentMethod_ShouldRefuseFree_AndFailWith503WithoutChanging()
    {
        await FluentActions.Awaiting(() => _plan.Service.ChangePaymentMethodAsync(COMPANY, OWNER, new PaymentMethodInsertInfo { PaymentMethod = "pix" }))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("O plano Grátis não tem cobrança.");

        OnPaid();
        _plan.UpdateFails = true;
        await FluentActions.Awaiting(() => _plan.Service.ChangePaymentMethodAsync(COMPANY, OWNER, new PaymentMethodInsertInfo { PaymentMethod = "boleto" }))
            .Should().ThrowAsync<PaymentUnavailableException>();
        Subscription.PaymentMethod.Should().Be(PaymentMethod.Pix);
    }

    [Fact]
    public async Task ChangePaymentMethod_ShouldBeOwnerOnly()
    {
        OnPaid();

        await FluentActions.Awaiting(() => _plan.Service.ChangePaymentMethodAsync(COMPANY, PlanFixture.EMPLOYEE_USER,
            new PaymentMethodInsertInfo { PaymentMethod = "pix" })).Should().ThrowAsync<ForbiddenException>();
    }

    // ---------- Alinhamento do ciclo na contratação (decisão 6) ----------

    [Fact]
    public async Task ContractConfirmation_ShouldAlignTheNextDueDateWithThePeriodEnd()
    {
        _plan.AddPayment(method: PaymentMethod.Boleto);
        _plan.Now = START.AddDays(2); // boleto pago 2 dias depois

        await _plan.ApplyRemoteAsync("pay_old1", GatewayCodes.STATUS_CONFIRMED);

        _plan.SubscriptionUpdates.Should().ContainSingle(u => u.SubscriptionId == "sub_old1"
            && u.Update.NextDueDate == new DateOnly(2027, 1, 4));
    }
}
