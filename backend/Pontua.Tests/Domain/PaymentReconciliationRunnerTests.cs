using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Pontua.Domain.Enums;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.DTO.Payments;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Infra.Interfaces.Repository;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Domain;

/// <summary>
/// Conciliação em segundo plano (008, T036/T039/T040; research R-05/R-07): pendentes recuperadas pelo ponto único, erro
/// num item não para os outros, desligado roda só o local, diária uma vez por dia, renovação sem registro, valor e
/// vencimento divergentes realinhados e cancelamentos pendentes executados quando o pagamento volta.
/// </summary>
public class PaymentReconciliationRunnerTests
{
    private const long COMPANY = PlanFixture.COMPANY;
    private static readonly DateTime START = PlanFixture.START; // 15:00 UTC: depois das 06:00 da diária

    private readonly PlanFixture _plan = new PlanFixture().WithProvider();
    private readonly List<PaymentReconciliationRun> _runs = new();
    private readonly HashSet<DateOnly> _dailyDates = new();
    private readonly PaymentReconciliationRunner _sut;

    private CompanySubscription Subscription => _plan.Subscription;

    public PaymentReconciliationRunnerTests()
    {
        var billing = _plan.Billing;
        billing.Setup(r => r.ListPaymentsToReconcileAsync(It.IsAny<DateTime>(), It.IsAny<int>()))
            .ReturnsAsync((DateTime before, int take) => _plan.Payments
                .Where(p => p.ProviderPaymentId != null && p.IsOpen && (p.LastSyncedAt == null || p.LastSyncedAt < before))
                .Take(take).ToList());
        billing.Setup(r => r.ListUnlinkedChangeAttemptsAsync(It.IsAny<DateTime>(), It.IsAny<int>()))
            .ReturnsAsync((DateTime before, int take) => _plan.Payments
                .Where(p => p.ProviderPaymentId == null && p.IsChangeAttempt && p.Status == PaymentStatus.Pending && p.CreatedAt < before)
                .Take(take).ToList());
        billing.Setup(r => r.TryStartDailyRunAsync(It.IsAny<DateOnly>(), It.IsAny<DateTime>()))
            .ReturnsAsync((DateOnly date, DateTime at) => _dailyDates.Add(date)
                ? new PaymentReconciliationRun { Kind = PaymentReconciliationRunKind.Daily, RunDate = date, StartedAt = at }
                : null);
        billing.Setup(r => r.SaveReconciliationRunAsync(It.IsAny<PaymentReconciliationRun>()))
            .ReturnsAsync((PaymentReconciliationRun run) =>
            {
                if (!_runs.Contains(run))
                    _runs.Add(run);
                return run;
            });
        billing.Setup(r => r.DeleteFrequentRunsBeforeAsync(It.IsAny<DateTime>())).ReturnsAsync(0);

        var repository = _plan.Repository;
        repository.Setup(r => r.ListCompanyIdsDueForTurnoverAsync(It.IsAny<DateTime>(), It.IsAny<int>()))
            .ReturnsAsync((DateTime now, int _) =>
                Subscription.CurrentPeriodEnd != null && Subscription.CurrentPeriodEnd <= now && !Subscription.IsBlocked
                    ? new List<long> { COMPANY } : new List<long>());
        repository.Setup(r => r.ListCompanyIdsWithProviderSubscriptionAsync(It.IsAny<int>()))
            .ReturnsAsync(() => Subscription.ProviderSubscriptionId != null && Subscription.ProviderCancelPendingAt == null
                                && Subscription.Plan != PlanCode.Free
                ? new List<long> { COMPANY } : new List<long>());
        repository.Setup(r => r.ListCompanyIdsWithProviderCancelPendingAsync(It.IsAny<int>()))
            .ReturnsAsync(() => Subscription.ProviderCancelPendingAt != null ? new List<long> { COMPANY } : new List<long>());

        var services = new ServiceCollection();
        services.AddSingleton<IPaymentEventService>(_plan.Events);
        services.AddSingleton<ISubscriptionService>(_plan.Service);
        services.AddSingleton(_plan.Billing.Object);
        services.AddSingleton(_plan.Repository.Object);
        services.AddSingleton(_plan.Gateway.Object);
        var provider = services.BuildServiceProvider();

        _sut = new PaymentReconciliationRunner(provider.GetRequiredService<IServiceScopeFactory>(), _plan.Clock.Object,
            Options.Create(_plan.Settings), NullLogger<PaymentReconciliationRunner>.Instance);
    }

    private void OnPaid(DateTime? start = null)
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, start ?? START.AddDays(-10));
        Subscription.ProviderSubscriptionId = "sub_cur";
        Subscription.PaymentMethod = PaymentMethod.Pix;
    }

    // ---------- Rodada frequente ----------

    [Fact]
    public async Task Frequent_ShouldRecoverAPendingPayment_WithoutWebhook()
    {
        var payment = _plan.AddPayment(lastSyncedAt: START.AddMinutes(-6));
        _plan.RemoteStatus = GatewayCodes.STATUS_CONFIRMED;

        var run = await _sut.RunFrequentAsync();

        run.Should().Match<PaymentReconciliationRun>(r => r.Kind == PaymentReconciliationRunKind.Frequent
            && r.ItemsChecked == 1 && r.ItemsChanged == 1 && r.ItemsFailed == 0 && r.FinishedAt == START);
        payment.Status.Should().Be(PaymentStatus.Confirmed);
        Subscription.Plan.Should().Be(PlanCode.Team);
        _runs.Should().ContainSingle();
    }

    [Fact]
    public async Task Frequent_ShouldSkipPaymentsCheckedRecently()
    {
        _plan.AddPayment(lastSyncedAt: START.AddMinutes(-4));
        _plan.RemoteStatus = GatewayCodes.STATUS_CONFIRMED;

        var run = await _sut.RunFrequentAsync();

        run.ItemsChecked.Should().Be(0);
        _plan.RemoteQueries.Should().Be(0);
    }

    [Fact]
    public async Task Frequent_AnErrorInOneItem_ShouldNotStopTheOthers()
    {
        _plan.AddPayment(lastSyncedAt: START.AddMinutes(-10));
        var second = _plan.AddPayment(lastSyncedAt: START.AddMinutes(-10));
        _plan.RemoteStatus = GatewayCodes.STATUS_CONFIRMED;
        _plan.Billing.Setup(r => r.GetPaymentByProviderIdAsync("pay_old1")).ThrowsAsync(new InvalidOperationException("falha"));

        var run = await _sut.RunFrequentAsync();

        run.ItemsChecked.Should().Be(2);
        run.ItemsFailed.Should().Be(1);
        run.ItemsChanged.Should().Be(1);
        second.Status.Should().Be(PaymentStatus.Confirmed);
    }

    [Fact]
    public async Task Frequent_WithPaymentDisabled_ShouldNotTalkToTheProvider()
    {
        _plan.Mode = GatewayCodes.MODE_DISABLED;
        _plan.AddPayment(lastSyncedAt: START.AddMinutes(-10));

        var run = await _sut.RunFrequentAsync();

        run.ItemsChecked.Should().Be(0);
        _plan.RemoteQueries.Should().Be(0);
        _runs.Should().ContainSingle("os contadores da rodada são gravados mesmo sem itens");
    }

    [Fact]
    public async Task Frequent_ShouldCloseAnInterruptedCardAttempt_WithoutProviderCharge()
    {
        var attempt = _plan.AddPayment(method: PaymentMethod.CreditCard);
        attempt.ProviderPaymentId = null;
        attempt.ProviderSubscriptionId = null;
        attempt.CreatedAt = START.AddMinutes(-30);

        var run = await _sut.RunFrequentAsync();

        run.ItemsChanged.Should().Be(1);
        attempt.Status.Should().Be(PaymentStatus.Canceled);
        attempt.FailureReason.Should().Be(SubscriptionService.PAYMENT_UNAVAILABLE_REASON);
    }

    // ---------- Cancelamento pendente no provedor (T040, R-07) ----------

    [Fact]
    public async Task ScheduledFree_WithPaymentDisabled_ShouldMarkTheProviderCancelAsPending_AndTheFrequentRoundExecuteItLater()
    {
        OnPaid(START.AddMonths(-1).AddDays(-1));
        _plan.Scheduled(PlanCode.Free);
        _plan.Mode = GatewayCodes.MODE_DISABLED;

        await _sut.RunDailyAsync(); // virada local: vai para o Grátis

        Subscription.Plan.Should().Be(PlanCode.Free);
        Subscription.ProviderCancelPendingAt.Should().NotBeNull();
        Subscription.ProviderSubscriptionId.Should().Be("sub_cur");
        _plan.CanceledSubscriptions.Should().BeEmpty();

        (await _sut.RunFrequentAsync()).ItemsChecked.Should().Be(0, "desligado: fica para quando a chave voltar");

        _plan.Mode = GatewayCodes.MODE_SANDBOX;
        var run = await _sut.RunFrequentAsync();

        run.ItemsChanged.Should().Be(1);
        _plan.CanceledSubscriptions.Should().Equal("sub_cur");
        Subscription.ProviderCancelPendingAt.Should().BeNull();
        Subscription.ProviderSubscriptionId.Should().BeNull();
    }

    [Fact]
    public async Task PendingCancel_ShouldStayMarked_WhenTheProviderFails()
    {
        Subscription.ProviderSubscriptionId = "sub_x";
        Subscription.ProviderCancelPendingAt = START.AddDays(-1);
        _plan.Gateway.Setup(g => g.CancelSubscriptionAsync("sub_x"))
            .ThrowsAsync(new PaymentGatewayFailureException(PaymentGatewayFailureKind.Unavailable, "fora"));

        var run = await _sut.RunFrequentAsync();

        run.ItemsFailed.Should().Be(1);
        Subscription.ProviderCancelPendingAt.Should().NotBeNull();
    }

    // ---------- Rotina diária ----------

    [Fact]
    public async Task Daily_ShouldRunOncePerDay()
    {
        (await _sut.RunDailyAsync()).Should().NotBeNull();
        (await _sut.RunDailyAsync()).Should().BeNull();

        _plan.Now = START.AddDays(1);
        (await _sut.RunDailyAsync()).Should().NotBeNull();
    }

    [Fact]
    public async Task Daily_ShouldWaitForTheConfiguredHour()
    {
        _plan.Now = new DateTime(2026, 12, 2, 5, 59, 0, DateTimeKind.Utc);

        (await _sut.RunDailyAsync()).Should().BeNull();

        _dailyDates.Should().BeEmpty();
    }

    [Fact]
    public async Task Daily_ShouldCreateTheRenewalMissingInPontua()
    {
        OnPaid(START.AddMonths(-1).AddDays(5)); // vigência termina em 5 dias
        _plan.SubscriptionPayments.Add(new GatewayPaymentInfo
        {
            ProviderPaymentId = "pay_ren1", ProviderSubscriptionId = "sub_cur", Status = GatewayCodes.STATUS_PENDING,
            Method = GatewayCodes.METHOD_PIX, AmountCents = 3990, DueDate = DateOnly.FromDateTime(Subscription.CurrentPeriodEnd!.Value)
        });

        var run = await _sut.RunDailyAsync();

        run!.ItemsChanged.Should().BeGreaterThan(0);
        _plan.Payments.Should().ContainSingle(p => p.Kind == PaymentKind.Renewal && p.ProviderPaymentId == "pay_ren1");
    }

    [Fact]
    public async Task Daily_ShouldRealignADivergentAmountAndDueDate()
    {
        OnPaid();
        var expectedDue = DateOnly.FromDateTime(Subscription.CurrentPeriodEnd!.Value.AddHours(-3));
        _plan.RemoteSubscription = new GatewaySubscriptionInfo
        {
            ProviderSubscriptionId = "sub_cur", AmountCents = 1990, NextDueDate = expectedDue.AddDays(-2)
        };

        var run = await _sut.RunDailyAsync();

        run!.ItemsChanged.Should().Be(1);
        _plan.SubscriptionUpdates.Should().ContainSingle(u => u.SubscriptionId == "sub_cur" && u.Update.AmountCents == 3990
            && u.Update.NextDueDate == expectedDue);
    }

    [Fact]
    public async Task Daily_ShouldNotTouchAnAlignedSubscription()
    {
        OnPaid();
        var expectedDue = DateOnly.FromDateTime(Subscription.CurrentPeriodEnd!.Value.AddHours(-3));
        _plan.RemoteSubscription = new GatewaySubscriptionInfo
        {
            ProviderSubscriptionId = "sub_cur", AmountCents = 3990, NextDueDate = expectedDue.AddMonths(1)
        };

        await _sut.RunDailyAsync();

        _plan.SubscriptionUpdates.Should().BeEmpty("com a renovação já gerada, o provedor aponta para o ciclo seguinte");
    }

    [Fact]
    public async Task Daily_WithPaymentDisabled_ShouldOnlyRunTheLocalTurnovers()
    {
        OnPaid(START.AddMonths(-1).AddDays(-1));
        _plan.Scheduled(PlanCode.Free);
        _plan.Mode = GatewayCodes.MODE_DISABLED;

        var run = await _sut.RunDailyAsync();

        run!.ItemsChecked.Should().Be(1);
        Subscription.Plan.Should().Be(PlanCode.Free);
        _plan.SubscriptionPaymentQueries.Should().Be(0);
        _plan.Gateway.Verify(g => g.GetSubscriptionAsync(It.IsAny<string>()), Times.Never);
    }

    // ---------- 008 (T060): valor com downgrade agendado; (T043) notificações do provedor ----------

    [Fact]
    public async Task Daily_WithAScheduledPaidDowngrade_ShouldExpectTheTargetPrice_NotTheCurrentOne()
    {
        _plan.OnPlan(PlanCode.Business, BillingPeriod.Monthly, START.AddDays(-10));
        Subscription.ProviderSubscriptionId = "sub_cur";
        _plan.Scheduled(PlanCode.Team, BillingPeriod.Monthly);
        var expectedDue = DateOnly.FromDateTime(Subscription.CurrentPeriodEnd!.Value.AddHours(-3));
        _plan.RemoteSubscription = new GatewaySubscriptionInfo
        {
            ProviderSubscriptionId = "sub_cur", AmountCents = 3990, NextDueDate = expectedDue
        };

        await _sut.RunDailyAsync();

        _plan.SubscriptionUpdates.Should().BeEmpty("o provedor já cobra o destino do downgrade agendado (R-03)");
    }

    [Fact]
    public async Task Daily_AfterProration_ShouldRestoreTheFullAmount()
    {
        OnPaid();
        Subscription.FullAmountCents = 3990;
        var expectedDue = DateOnly.FromDateTime(Subscription.CurrentPeriodEnd!.Value.AddHours(-3));
        _plan.RemoteSubscription = new GatewaySubscriptionInfo
        {
            ProviderSubscriptionId = "sub_cur", AmountCents = 1463, NextDueDate = expectedDue
        };

        await _sut.RunDailyAsync();

        _plan.SubscriptionUpdates.Should().ContainSingle(u => u.Update.AmountCents == 3990);
    }

    [Fact]
    public async Task Daily_ShouldDisableProviderNotifications_ForCustomersThatStillHaveThem()
    {
        _plan.WithProfile("cus_legacy");

        var run = await _sut.RunDailyAsync();

        _plan.NotificationsDisabled.Should().Equal("cus_legacy");
        _plan.Profile!.ProviderNotificationsDisabledAt.Should().Be(START);
        run!.ItemsChanged.Should().BeGreaterThan(0);

        _dailyDates.Clear();
        await _sut.RunDailyAsync();
        _plan.NotificationsDisabled.Should().ContainSingle("uma vez desligadas, a diária não repete");
    }

    [Fact]
    public async Task Daily_WhenDisablingNotificationsFails_ShouldKeepTheMark_AndTryAgainNextDay()
    {
        _plan.WithProfile("cus_legacy");
        _plan.DisableNotificationsFails = true;

        await _sut.RunDailyAsync();

        _plan.Profile!.ProviderNotificationsDisabledAt.Should().BeNull();
    }
}
