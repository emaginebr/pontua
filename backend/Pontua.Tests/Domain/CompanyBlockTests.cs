using FluentAssertions;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Models;
using Pontua.DTO.Payments;
using Pontua.DTO.Plans;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Domain;

/// <summary>Bloqueio por falta de pagamento (005, US3 / T035; R-06, data-model.md › Transições/Regras).</summary>
public class CompanyBlockTests
{
    private const long COMPANY = PlanFixture.COMPANY;
    private const long OWNER = PlanFixture.OWNER_USER;
    private static readonly DateTime START = PlanFixture.START;
    private static readonly DateTime END = START.AddMonths(1); // 2027-01-02 12:00 em São Paulo

    /// <summary>Fim do dia seguinte ao vencimento (2027-01-03) em São Paulo = 2027-01-04 00:00 -03:00.</summary>
    private static readonly DateTime DEADLINE = new(2027, 1, 4, 3, 0, 0, DateTimeKind.Utc);

    private readonly PlanFixture _plan = new PlanFixture().WithProvider();
    private CompanySubscription Subscription => _plan.Subscription;

    private void OnPaid(PlanCode plan = PlanCode.Team)
    {
        _plan.OnPlan(plan, BillingPeriod.Monthly, START);
        Subscription.ProviderSubscriptionId = "sub_cur";
        Subscription.PaymentMethod = PaymentMethod.Pix;
    }

    private Payment AddRenewal(PaymentStatus status = PaymentStatus.Pending)
    {
        var renewal = _plan.AddPayment(kind: PaymentKind.Renewal, status: status);
        renewal.ProviderSubscriptionId = "sub_cur";
        renewal.CreatedByUserId = null;
        renewal.PeriodStart = END;
        renewal.PeriodEnd = END.AddMonths(1);
        return renewal;
    }

    /// <summary>Empresa bloqueada pela renovação vencida (via aviso OVERDUE).</summary>
    private async Task<Payment> BlockedByOverdueAsync()
    {
        OnPaid();
        var renewal = AddRenewal();
        _plan.Now = END.AddDays(1);
        await _plan.Events.ApplyAsync(renewal.ProviderPaymentId!, GatewayCodes.STATUS_OVERDUE);
        return renewal;
    }

    // ---------- Bloqueio ----------

    [Fact]
    public async Task OverdueRenewal_ShouldBlock_WithHistory()
    {
        var renewal = await BlockedByOverdueAsync();

        renewal.Status.Should().Be(PaymentStatus.Overdue);
        Subscription.BlockedAt.Should().Be(END.AddDays(1));
        Subscription.BlockedPaymentId.Should().Be(renewal.PaymentId);
        _plan.Changes.Should().ContainSingle(c => c.Kind == PlanChangeKind.Blocked && c.PaymentId == renewal.PaymentId
            && c.ToPlan == PlanCode.Team);
        (await _plan.Service.GetSummaryAsync(COMPANY)).Blocked.Should().BeTrue();
        var overview = await _plan.Service.GetOverviewAsync(COMPANY, OWNER);
        overview.Subscription.Blocked.Should().BeEquivalentTo(new BlockedInfo { Since = new DateOnly(2027, 1, 3), PaymentId = renewal.PaymentId });
        overview.PendingPayment!.Status.Should().Be("overdue");
    }

    [Fact]
    public async Task OverdueTwice_ShouldBlockOnce()
    {
        var renewal = await BlockedByOverdueAsync();

        await _plan.Events.ApplyAsync(renewal.ProviderPaymentId!, GatewayCodes.STATUS_OVERDUE);

        _plan.Changes.Count(c => c.Kind == PlanChangeKind.Blocked).Should().Be(1);
    }

    [Theory]
    [InlineData(PaymentKind.Renewal)]
    [InlineData(PaymentKind.Contract)]
    public async Task RefundOrChargebackOfTheConfirmedPayment_ShouldBlock(PaymentKind kind)
    {
        OnPaid();
        var payment = kind == PaymentKind.Renewal ? AddRenewal(PaymentStatus.Confirmed) : _plan.AddPayment(status: PaymentStatus.Confirmed);
        payment.ProviderSubscriptionId = "sub_cur";

        await _plan.Events.ApplyAsync(payment.ProviderPaymentId!, GatewayCodes.STATUS_REFUNDED);

        payment.Status.Should().Be(PaymentStatus.Refunded);
        Subscription.IsBlocked.Should().BeTrue();
        Subscription.BlockedPaymentId.Should().Be(payment.PaymentId);
    }

    [Fact]
    public async Task LazyBlock_ShouldStartAtTheEndOfTheDayAfterTheDueDate_WithoutConfirmation()
    {
        OnPaid();
        var renewal = AddRenewal();

        _plan.Now = DEADLINE.AddMinutes(-1);
        (await _plan.Service.GetSummaryAsync(COMPANY)).Blocked.Should().BeFalse();

        _plan.Now = DEADLINE.AddHours(5);
        (await _plan.Service.GetSummaryAsync(COMPANY)).Blocked.Should().BeTrue();

        Subscription.BlockedAt.Should().Be(DEADLINE, "as marcações offline até o prazo continuam aceitas");
        Subscription.BlockedPaymentId.Should().Be(renewal.PaymentId);
        Subscription.Plan.Should().Be(PlanCode.Team);
    }

    [Fact]
    public async Task LazyBlock_ShouldAlsoCoverInheritedPaidPlansWithoutSubscription()
    {
        _plan.OnPlan(PlanCode.Business, BillingPeriod.Monthly, START);
        _plan.Now = DEADLINE;

        (await _plan.Service.GetBlockedAtAsync(COMPANY)).Should().Be(DEADLINE);
        Subscription.BlockedPaymentId.Should().BeNull();
    }

    [Fact]
    public async Task FreeIsNeverBlocked()
    {
        _plan.Now = START.AddYears(2);

        (await _plan.Service.GetBlockedAtAsync(COMPANY)).Should().BeNull();
        (await _plan.Service.BlockAsync(Subscription, null, _plan.Now)).Should().BeFalse();
        Subscription.IsBlocked.Should().BeFalse();
    }

    [Fact]
    public async Task GetBlockedAtAsync_ShouldNotLock_WhenAlreadyBlocked()
    {
        await BlockedByOverdueAsync();
        var locks = _plan.Locks;
        _plan.Now = END.AddDays(40);

        (await _plan.Service.GetBlockedAtAsync(COMPANY)).Should().NotBeNull();

        _plan.Locks.Should().Be(locks, "bloqueada, a vigência fica parada e a leitura não trava");
    }

    // ---------- Desbloqueio pelo pagamento ----------

    [Fact]
    public async Task PayingTheOverdueRenewal_ShouldUnblock_AndStartFromThePreviousEnd()
    {
        var renewal = await BlockedByOverdueAsync();
        _plan.Now = END.AddDays(3);

        await _plan.Events.ApplyAsync(renewal.ProviderPaymentId!, GatewayCodes.STATUS_CONFIRMED);

        Subscription.IsBlocked.Should().BeFalse();
        Subscription.BlockedPaymentId.Should().BeNull();
        Subscription.CurrentPeriodStart.Should().Be(END);
        _plan.Changes.Select(c => c.Kind).Should().Equal(PlanChangeKind.Blocked, PlanChangeKind.Renewal, PlanChangeKind.Unblocked);
    }

    // ---------- Troca de plano com a empresa bloqueada ----------

    [Fact]
    public async Task Free_WithinLimits_ShouldApplyAtOnce_CancelAtTheProvider_AndUnblock()
    {
        var renewal = await BlockedByOverdueAsync();
        _plan.Members = 4;

        var result = await _plan.Service.ChangeAsync(COMPANY, OWNER, new PlanChangeInsertInfo { Plan = "free" });

        result.Result.Should().Be("applied");
        Subscription.Plan.Should().Be(PlanCode.Free);
        Subscription.IsBlocked.Should().BeFalse();
        Subscription.ProviderSubscriptionId.Should().BeNull();
        Subscription.CurrentPeriodStart.Should().Be(_plan.Now);
        renewal.Status.Should().Be(PaymentStatus.Canceled);
        _plan.CanceledSubscriptions.Should().Equal("sub_cur");
        _plan.CanceledPayments.Should().Equal(renewal.ProviderPaymentId);
        _plan.Changes.Select(c => c.Kind).Should().Equal(
            PlanChangeKind.Blocked, PlanChangeKind.DowngradeApplied, PlanChangeKind.Unblocked);
        result.Overview.Subscription.Blocked.Should().BeNull();
    }

    [Fact]
    public async Task Free_OverTheLimits_ShouldReturnTheGap_AndStayBlocked()
    {
        await BlockedByOverdueAsync();
        _plan.Teams = 2;

        var act = () => _plan.Service.ChangeAsync(COMPANY, OWNER, new PlanChangeInsertInfo { Plan = "free" });

        var error = (await act.Should().ThrowAsync<PlanLimitException>()).Which;
        error.Code.Should().Be("plan_downgrade_blocked");
        error.Gap!.TeamsToRemove.Should().Be(2);
        Subscription.IsBlocked.Should().BeTrue();
        _plan.CanceledSubscriptions.Should().BeEmpty();
    }

    [Theory]
    [InlineData("business", "monthly")]
    [InlineData("team", "yearly")]
    [InlineData("team", "monthly")]
    public async Task PaidDestination_WhileBlocked_ShouldBeCompanyBlocked(string plan, string period)
    {
        await BlockedByOverdueAsync();
        _plan.WithProfile("cus_1");

        var act = () => _plan.Service.ChangeAsync(COMPANY, OWNER,
            new PlanChangeInsertInfo { Plan = plan, BillingPeriod = period, PaymentMethod = "pix" });

        var error = (await act.Should().ThrowAsync<CompanyBlockedException>()).Which;
        error.Message.Should().Be(CompanyBlockedException.OWNER_MESSAGE);
        _plan.Charges.Should().BeEmpty();
    }

    [Fact]
    public async Task PaymentMethodChange_ShouldWorkWhileBlocked()
    {
        var renewal = await BlockedByOverdueAsync();

        await _plan.Service.ChangePaymentMethodAsync(COMPANY, OWNER, new PaymentMethodInsertInfo { PaymentMethod = "boleto" });

        renewal.Method.Should().Be(PaymentMethod.Boleto);
    }

    // ---------- Simulado ----------

    [Fact]
    public async Task Simulated_DeclinedRenewal_ShouldBlock_AndPayingTheSamePlanShouldUnblock()
    {
        var plan = new PlanFixture();
        plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START);
        plan.Declines = true;
        plan.Now = END.AddDays(2);
        (await plan.Service.GetSummaryAsync(COMPANY)).Blocked.Should().BeTrue();
        plan.Subscription.BlockedAt.Should().Be(END);

        // Ainda recusando: payment_declined e segue bloqueada.
        var declined = () => plan.Service.ChangeAsync(COMPANY, OWNER, new PlanChangeInsertInfo { Plan = "team", BillingPeriod = "monthly" });
        (await declined.Should().ThrowAsync<PlanLimitException>()).Which.Code.Should().Be("payment_declined");
        plan.Subscription.IsBlocked.Should().BeTrue();

        plan.Declines = false;
        var result = await plan.Service.ChangeAsync(COMPANY, OWNER, new PlanChangeInsertInfo { Plan = "team", BillingPeriod = "monthly" });

        result.Result.Should().Be("applied");
        plan.Subscription.IsBlocked.Should().BeFalse();
        plan.Subscription.CurrentPeriodStart.Should().Be(END);
        plan.Changes.Select(c => c.Kind).Should().Equal(
            PlanChangeKind.Renewal, PlanChangeKind.Blocked, PlanChangeKind.Renewal, PlanChangeKind.Renewal, PlanChangeKind.Unblocked);
    }

    [Fact]
    public async Task Simulated_BlockedCompany_CanGoToFree()
    {
        var plan = new PlanFixture();
        plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START);
        plan.Declines = true;
        plan.Now = END.AddDays(2);

        await plan.Service.ChangeAsync(COMPANY, OWNER, new PlanChangeInsertInfo { Plan = "free" });

        plan.Subscription.Plan.Should().Be(PlanCode.Free);
        plan.Subscription.IsBlocked.Should().BeFalse();
    }
}
