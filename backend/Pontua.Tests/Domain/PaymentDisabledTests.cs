using FluentAssertions;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.DTO.Billing;
using Pontua.DTO.Payments;
using Pontua.DTO.Plans;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Domain;

/// <summary>
/// T047 (008, US5; research R-07): pagamento desligado (provedor sem chave → <c>DisabledPaymentGatewayAppService</c>).
/// Ações que cobram → 503 <c>payment_unavailable</c> sem gravar nada nem chamar a porta; downgrade agendado, cancelamento
/// do agendamento, Grátis no bloqueio (com <c>provider_cancel_pending_at</c>), leitura e a checagem de bloqueio usada
/// pela marcação de ponto seguem funcionando, sem chamadas ao provedor.
/// </summary>
public class PaymentDisabledTests
{
    private const long COMPANY = PlanFixture.COMPANY;
    private const long OWNER = PlanFixture.OWNER_USER;
    private static readonly DateTime START = PlanFixture.START;

    private readonly PlanFixture _plan = new PlanFixture(savedCardEnabled: true).WithDisabledPayments();
    private SubscriptionService Sut => _plan.Service;
    private CompanySubscription Subscription => _plan.Subscription;

    public PaymentDisabledTests()
    {
        _plan.WithProfile("cus_1");
    }

    private void OnPaidTeam()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START.AddDays(-10));
        Subscription.ProviderSubscriptionId = "sub_cur";
        Subscription.PaymentMethod = PaymentMethod.Pix;
    }

    private static async Task ShouldBeUnavailable(Func<Task> act)
    {
        var error = (await act.Should().ThrowAsync<PaymentUnavailableException>()).Which;
        error.Code.Should().Be("payment_unavailable");
        error.Message.Should().Be("Pagamento temporariamente indisponível. Tente de novo mais tarde.");
    }

    // ---------- Ações que cobram: 503 ----------

    [Theory]
    [InlineData("pix")]
    [InlineData("boleto")]
    public async Task ImmediatePaidChange_ShouldReturn503_WithoutWritingOrCallingTheProvider(string method)
    {
        await ShouldBeUnavailable(() => Sut.ChangeAsync(COMPANY, OWNER,
            new PlanChangeInsertInfo { Plan = "team", BillingPeriod = "monthly", PaymentMethod = method }));

        _plan.Payments.Should().BeEmpty();
        _plan.Changes.Should().BeEmpty();
        _plan.DisabledGatewayCalls.Should().BeEmpty();
        Subscription.Plan.Should().Be(PlanCode.Free);
    }

    [Fact]
    public async Task ImmediatePaidChange_WithCard_ShouldReturn503()
    {
        OnPaidTeam();

        await ShouldBeUnavailable(() => Sut.ChangeAsync(COMPANY, OWNER,
            new PlanChangeInsertInfo { Plan = "business", BillingPeriod = "monthly", Payment = PlanFixture.Card() }));

        _plan.Payments.Should().BeEmpty();
        _plan.DisabledGatewayCalls.Should().BeEmpty();
        Subscription.Plan.Should().Be(PlanCode.Team);
    }

    [Fact]
    public async Task PayingARenewal_ShouldReturn503()
    {
        OnPaidTeam();
        var renewal = _plan.AddPayment(kind: PaymentKind.Renewal);
        renewal.ProviderSubscriptionId = "sub_cur";

        await ShouldBeUnavailable(() => _plan.BillingService.PayAsync(COMPANY, OWNER, renewal.PaymentId, PlanFixture.Card()));

        renewal.Status.Should().Be(PaymentStatus.Pending);
        _plan.DisabledGatewayCalls.Should().BeEmpty();
    }

    [Theory]
    [InlineData("creditCard")]
    [InlineData("boleto")]
    public async Task ChangingTheRenewalMethod_ShouldReturn503(string method)
    {
        OnPaidTeam();
        var card = PlanFixture.Card();
        var info = new PaymentMethodInsertInfo { Method = method };
        if (method == "creditCard")
        {
            info.CreditCard = card.CreditCard;
            info.CreditCardHolder = card.CreditCardHolder;
        }

        await ShouldBeUnavailable(() => Sut.ChangePaymentMethodAsync(COMPANY, OWNER, info));

        Subscription.PaymentMethod.Should().Be(PaymentMethod.Pix);
        _plan.DisabledGatewayCalls.Should().BeEmpty();
    }

    // ---------- O que segue funcionando ----------

    [Fact]
    public async Task ScheduledDowngrade_ShouldBeRecordedLocally()
    {
        _plan.OnPlan(PlanCode.Business, BillingPeriod.Monthly, START);
        Subscription.ProviderSubscriptionId = "sub_cur";

        var result = await Sut.ChangeAsync(COMPANY, OWNER, new PlanChangeInsertInfo { Plan = "team", BillingPeriod = "monthly" });

        result.Result.Should().Be(PlanCodes.RESULT_SCHEDULED);
        Subscription.ScheduledPlan.Should().Be(PlanCode.Team);
        _plan.DisabledGatewayCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task ScheduledFree_ShouldBeRecordedLocally()
    {
        OnPaidTeam();

        await Sut.ChangeAsync(COMPANY, OWNER, new PlanChangeInsertInfo { Plan = "free" });

        Subscription.ScheduledPlan.Should().Be(PlanCode.Free);
        _plan.DisabledGatewayCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task CancelingTheScheduledChange_ShouldWorkLocally()
    {
        _plan.OnPlan(PlanCode.Business, BillingPeriod.Monthly, START).Scheduled(PlanCode.Team, BillingPeriod.Monthly);
        Subscription.ProviderSubscriptionId = "sub_cur";

        await Sut.CancelScheduledAsync(COMPANY, OWNER);

        Subscription.ScheduledPlan.Should().BeNull();
        _plan.DisabledGatewayCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task FreeWhileBlocked_ShouldApplyNow_AndMarkTheProviderCancelAsPending()
    {
        OnPaidTeam();
        Subscription.BlockedAt = START;

        await Sut.ChangeAsync(COMPANY, OWNER, new PlanChangeInsertInfo { Plan = "free" });

        Subscription.Plan.Should().Be(PlanCode.Free);
        Subscription.IsBlocked.Should().BeFalse();
        Subscription.ProviderCancelPendingAt.Should().Be(START);
        _plan.DisabledGatewayCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task Reading_ShouldWork_AndShowPaymentsDisabled()
    {
        OnPaidTeam();
        var open = _plan.AddPayment(kind: PaymentKind.Renewal);
        open.LastSyncedAt = null;

        var overview = await Sut.GetOverviewAsync(COMPANY, OWNER);
        var summary = await Sut.GetSummaryAsync(COMPANY);
        var detail = await _plan.BillingService.GetPaymentAsync(COMPANY, OWNER, open.PaymentId);
        var blockedAt = await Sut.GetBlockedAtAsync(COMPANY); // filtro de bloqueio usado na marcação de ponto

        overview.PaymentMode.Should().Be(GatewayCodes.MODE_DISABLED);
        overview.Payments.Enabled.Should().BeFalse();
        overview.Payments.Methods.Should().BeEmpty();
        overview.Payments.SavedCardEnabled.Should().BeFalse("sem pagamento não há como usar o cartão salvo");
        summary.Should().NotBeNull();
        detail.PaymentId.Should().Be(open.PaymentId);
        blockedAt.Should().BeNull();
        _plan.DisabledGatewayCalls.Should().NotContain(new[] { "GetPayment", "ListSubscriptionPayments" },
            "a leitura não tenta reconciliar com o provedor desligado");
    }

    [Fact]
    public async Task SavingTheBillingProfile_ShouldWorkLocally()
    {
        await _plan.BillingService.SaveProfileAsync(COMPANY, OWNER, new BillingProfileInsertInfo
        {
            Name = "Padaria Sol Ltda", CpfCnpj = "12.345.678/0001-95", Email = "novo@padaria.com"
        });

        _plan.Profile!.Email.Should().Be("novo@padaria.com");
        _plan.DisabledGatewayCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task ReconcilingOpenPayments_ShouldDoNothing()
    {
        OnPaidTeam();
        _plan.AddPayment(kind: PaymentKind.Renewal);

        var applied = await _plan.Events.ReconcileOpenPaymentsAsync(COMPANY);

        applied.Should().BeFalse();
        _plan.DisabledGatewayCalls.Should().BeEmpty();
    }
}
