using FluentAssertions;
using Moq;
using Pontua.Domain.Enums;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.DTO.Payments;
using Pontua.DTO.Plans;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Domain;

/// <summary>
/// T026 (US3): emails de mudança de plano gerados no <c>RecordAsync</c> (R-10; FR-022–FR-024, FR-029). Upgrade e troca
/// de periodicidade aplicados pelos 3 caminhos (cartão síncrono, webhook, reconciliação), downgrade agendado, Grátis
/// imediato com a empresa bloqueada, downgrade cancelado; nada para as mudanças do sistema; destinatário = responsável
/// atual; dedupe <c>plan:{planChangeId}</c>; enfileirado na mesma transação; sem CPF/CNPJ no payload.
/// </summary>
public class PlanChangeEmailTests
{
    private const long COMPANY = PlanFixture.COMPANY;
    private const long OWNER = PlanFixture.OWNER_USER;
    private static readonly DateTime START = PlanFixture.START; // 2026-12-02 12:00 em São Paulo
    private static readonly DateTime END = START.AddMonths(1);  // 2027-01-02 12:00 em São Paulo

    private static PlanChangeInsertInfo Change(string plan, string? period = "monthly", string? method = "pix") =>
        new() { Plan = plan, BillingPeriod = period, PaymentMethod = method };

    private static PaymentWebhookInfo Webhook(string eventId, string status, string paymentId) => new()
    {
        ProviderEventId = eventId,
        Event = "PAYMENT_RECEIVED",
        ProviderPaymentId = paymentId,
        Status = status,
        ReleasesAccess = status == GatewayCodes.STATUS_CONFIRMED
    };

    private static void ShouldBeUpgrade(PlanFixture plan, PlanChangeKind kind, string previous, string next, string amount,
        string validUntil)
    {
        var change = plan.Changes.Single(c => c.Kind == kind && c.PaymentResult == PaymentResult.Approved);
        var email = plan.Enqueued.Should().ContainSingle().Which;
        email.Type.Should().Be(EmailType.PlanUpgraded);
        email.To.Should().Be(PlanFixture.OWNER_EMAIL);
        email.DedupeKey.Should().Be($"plan:{change.PlanChangeId}");
        email.InTransaction.Should().BeTrue("o email entra no outbox na mesma transação da troca");
        email.Values.Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["firstName"] = "Ana",
            ["companyName"] = "Padaria Sol",
            ["previousPlan"] = previous,
            ["newPlan"] = next,
            ["amount"] = amount,
            ["validUntil"] = validUntil
        });
    }

    // ---------- plan-upgraded: os 3 caminhos ----------

    [Fact]
    public async Task Upgrade_ByCreditCardConfirmedSynchronously_ShouldEnqueuePlanUpgraded()
    {
        var plan = new PlanFixture().WithProvider();
        plan.WithProfile("cus_1");
        plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START.AddDays(-10));
        plan.Subscription.ProviderSubscriptionId = "sub_prev";
        await plan.Service.ChangeAsync(COMPANY, OWNER,
            new PlanChangeInsertInfo { Plan = "business", BillingPeriod = "yearly", Payment = PlanFixture.Card() });

        ShouldBeUpgrade(plan, PlanChangeKind.Upgrade, "Equipe mensal", "Empresa anual", "R$ 959,00/ano", "02/12/2027");
    }

    [Fact]
    public async Task Upgrade_ConfirmedByWebhook_ShouldEnqueuePlanUpgraded_Once()
    {
        var plan = new PlanFixture().WithProvider();
        var payment = plan.AddPayment(plan: PlanCode.Business, period: BillingPeriod.Yearly);
        plan.RemoteStatus = GatewayCodes.STATUS_CONFIRMED;
        plan.Now = START.AddHours(5);
        plan.Enqueued.Should().BeEmpty("a cobrança pendente ainda não mudou o plano");

        await plan.Events.HandleWebhookAsync(Webhook("evt_1", GatewayCodes.STATUS_CONFIRMED, payment.ProviderPaymentId!));
        await plan.Events.HandleWebhookAsync(Webhook("evt_2", GatewayCodes.STATUS_CONFIRMED, payment.ProviderPaymentId!));

        ShouldBeUpgrade(plan, PlanChangeKind.Upgrade, "Grátis", "Empresa anual", "R$ 959,00/ano", "02/12/2027");
    }

    [Fact]
    public async Task Upgrade_ConfirmedByReconciliation_ShouldEnqueuePlanUpgraded()
    {
        var plan = new PlanFixture().WithProvider();
        var payment = plan.AddPayment(lastSyncedAt: START.AddSeconds(-30));
        plan.RemoteStatus = GatewayCodes.STATUS_CONFIRMED;

        (await plan.Events.ReconcileAsync(payment)).Should().Be(PaymentEventOutcome.Applied);

        ShouldBeUpgrade(plan, PlanChangeKind.Upgrade, "Grátis", "Equipe mensal", "R$ 39,90/mês", "02/01/2027");
    }

    [Fact]
    public async Task PeriodChange_MonthlyToYearly_ShouldEnqueuePlanUpgraded_WithThePeriodInThePlanName()
    {
        var plan = new PlanFixture();
        plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START.AddDays(-10));

        await plan.Service.ChangeAsync(COMPANY, OWNER, Change("team", "yearly"));

        ShouldBeUpgrade(plan, PlanChangeKind.PeriodChange, "Equipe mensal", "Equipe anual", "R$ 399,00/ano", "02/12/2027");
    }

    [Fact]
    public async Task DeclinedUpgrade_ShouldNotSendEmail()
    {
        var plan = new PlanFixture { Declines = true };

        var act = () => plan.Service.ChangeAsync(COMPANY, OWNER, Change("team"));

        await act.Should().ThrowAsync<Pontua.Domain.Exceptions.PaymentRefusedException>();
        plan.Changes.Should().Contain(c => c.Kind == PlanChangeKind.Upgrade && c.PaymentResult == PaymentResult.Declined);
        plan.Enqueued.Should().BeEmpty("o plano não mudou");
    }

    // ---------- plan-downgrade-scheduled / canceled ----------

    [Theory]
    [InlineData("team", "monthly", "Equipe mensal")]
    [InlineData("free", null, "Grátis")]
    public async Task ScheduledDowngrade_ShouldEnqueueWithTheEffectiveDateInTheCompanyTimeZone(string target, string? period, string newPlan)
    {
        var plan = new PlanFixture();
        plan.OnPlan(PlanCode.Business, BillingPeriod.Monthly, START);

        await plan.Service.ChangeAsync(COMPANY, OWNER, Change(target, period));

        var change = plan.Changes.Single(c => c.Kind == PlanChangeKind.DowngradeScheduled);
        var email = plan.Enqueued.Should().ContainSingle().Which;
        email.Type.Should().Be(EmailType.PlanDowngradeScheduled);
        email.To.Should().Be(PlanFixture.OWNER_EMAIL);
        email.DedupeKey.Should().Be($"plan:{change.PlanChangeId}");
        email.InTransaction.Should().BeTrue();
        email.Values.Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["firstName"] = "Ana",
            ["companyName"] = "Padaria Sol",
            ["currentPlan"] = "Empresa mensal",
            ["newPlan"] = newPlan,
            ["effectiveDate"] = "02/01/2027"
        });
    }

    [Fact]
    public async Task ScheduledDowngrade_EffectiveDate_ShouldUseTheLocalDate_NotTheUtcDate()
    {
        var plan = new PlanFixture();
        // 2026-12-03 01:00 UTC = 2026-12-02 22:00 em São Paulo; vigência até 2027-01-02 22:00 local (03/01 em UTC).
        plan.OnPlan(PlanCode.Business, BillingPeriod.Monthly, new DateTime(2026, 12, 3, 1, 0, 0, DateTimeKind.Utc));

        await plan.Service.ChangeAsync(COMPANY, OWNER, Change("team"));

        plan.Enqueued.Single().Values["effectiveDate"].Should().Be("02/01/2027");
    }

    [Fact]
    public async Task ImmediateFree_WithTheCompanyBlocked_ShouldEnqueueDowngradeScheduled_EffectiveNow_AndNothingElse()
    {
        var plan = new PlanFixture().WithProvider();
        plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START);
        plan.Subscription.ProviderSubscriptionId = "sub_cur";
        var renewal = plan.AddPayment(kind: PaymentKind.Renewal);
        renewal.ProviderSubscriptionId = "sub_cur";
        renewal.CreatedByUserId = null;
        renewal.PeriodStart = END;
        plan.Now = END.AddDays(1);
        await plan.ApplyRemoteAsync(renewal.ProviderPaymentId!, GatewayCodes.STATUS_OVERDUE);
        plan.Subscription.IsBlocked.Should().BeTrue();
        // 008 (R-06): o vencimento gera o aviso de cobrança vencida, que não é email de plano.
        plan.Enqueued.Should().OnlyContain(e => e.Type == EmailType.PaymentOverdue, "bloqueio é mudança do sistema (FR-024)");
        plan.Enqueued.Clear();

        await plan.Service.ChangeAsync(COMPANY, OWNER, new PlanChangeInsertInfo { Plan = "free" });

        plan.Changes.Select(c => c.Kind).Should().Equal(
            PlanChangeKind.Blocked, PlanChangeKind.DowngradeApplied, PlanChangeKind.Unblocked);
        var applied = plan.Changes.Single(c => c.Kind == PlanChangeKind.DowngradeApplied);
        var email = plan.Enqueued.Should().ContainSingle().Which;
        email.Type.Should().Be(EmailType.PlanDowngradeScheduled);
        email.DedupeKey.Should().Be($"plan:{applied.PlanChangeId}");
        email.InTransaction.Should().BeTrue();
        email.Values["currentPlan"].Should().Be("Equipe mensal");
        email.Values["newPlan"].Should().Be("Grátis");
        email.Values["effectiveDate"].Should().BeEmpty("vazio = vale a partir de agora");
    }

    [Fact]
    public async Task CanceledDowngrade_ShouldEnqueuePlanDowngradeCanceled()
    {
        var plan = new PlanFixture();
        plan.OnPlan(PlanCode.Business, BillingPeriod.Monthly, START).Scheduled(PlanCode.Team, BillingPeriod.Monthly);

        await plan.Service.CancelScheduledAsync(COMPANY, OWNER);

        var change = plan.Changes.Single(c => c.Kind == PlanChangeKind.DowngradeCanceled);
        var email = plan.Enqueued.Should().ContainSingle().Which;
        email.Type.Should().Be(EmailType.PlanDowngradeCanceled);
        email.DedupeKey.Should().Be($"plan:{change.PlanChangeId}");
        email.InTransaction.Should().BeTrue();
        email.Values.Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["firstName"] = "Ana",
            ["companyName"] = "Padaria Sol",
            ["currentPlan"] = "Empresa mensal",
            ["canceledPlan"] = "Equipe mensal"
        });
    }

    [Fact]
    public async Task CancelWithoutScheduledChange_ShouldNotSendEmail()
    {
        var plan = new PlanFixture();
        plan.OnPlan(PlanCode.Business, BillingPeriod.Monthly, START);

        await plan.Service.CancelScheduledAsync(COMPANY, OWNER);

        plan.Enqueued.Should().BeEmpty();
    }

    // ---------- Mudanças do sistema: nada ----------

    [Fact]
    public async Task Initial_ShouldNotSendEmail()
    {
        var plan = new PlanFixture();

        await plan.InTransactionAsync(() => plan.Service.CreateFreeAsync(COMPANY, START, OWNER));

        plan.Enqueued.Should().BeEmpty();
    }

    [Fact]
    public async Task Renewal_AndScheduledDowngradeApplied_ShouldNotSendEmail()
    {
        var plan = new PlanFixture();
        plan.OnPlan(PlanCode.Business, BillingPeriod.Monthly, START);

        plan.Now = END.AddHours(1);
        await plan.Service.GetSummaryAsync(COMPANY); // virada: renovação
        plan.Changes.Should().Contain(c => c.Kind == PlanChangeKind.Renewal);

        plan.Scheduled(PlanCode.Free);
        plan.Enqueued.Clear();
        plan.Now = END.AddMonths(1).AddHours(1);
        await plan.Service.GetSummaryAsync(COMPANY); // virada: Grátis agendado aplicado pelo sistema

        plan.Changes.Should().Contain(c => c.Kind == PlanChangeKind.DowngradeApplied);
        plan.Enqueued.Should().BeEmpty();
    }

    [Fact]
    public async Task BlockedAndUnblocked_ShouldNotSendEmail()
    {
        var plan = new PlanFixture().WithProvider();
        plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START);
        plan.Subscription.ProviderSubscriptionId = "sub_cur";
        var renewal = plan.AddPayment(kind: PaymentKind.Renewal);
        renewal.ProviderSubscriptionId = "sub_cur";
        renewal.CreatedByUserId = null;
        renewal.PeriodStart = END;
        plan.Now = END.AddDays(1);

        await plan.ApplyRemoteAsync(renewal.ProviderPaymentId!, GatewayCodes.STATUS_OVERDUE);
        plan.Now = END.AddDays(3);
        await plan.ApplyRemoteAsync(renewal.ProviderPaymentId!, GatewayCodes.STATUS_CONFIRMED);

        plan.Changes.Select(c => c.Kind).Should().Equal(PlanChangeKind.Blocked, PlanChangeKind.Renewal, PlanChangeKind.Unblocked);
        // Nenhum email de plano; só os avisos de cobrança da 008 (vencida e confirmada — R-06).
        plan.Enqueued.Select(e => e.Type).Distinct().Should().BeEquivalentTo(new[] { EmailType.PaymentOverdue, EmailType.PaymentConfirmed });
    }

    // ---------- Destinatário e privacidade ----------

    [Fact]
    public async Task Recipient_ShouldBeTheCurrentOwner_EvenIfSomeoneElseStartedTheChange()
    {
        const long newOwner = 42;
        var plan = new PlanFixture().WithProvider();
        var payment = plan.AddPayment(); // iniciada pelo responsável anterior (OWNER_USER)
        plan.RemoteStatus = GatewayCodes.STATUS_CONFIRMED;
        plan.Companies.Setup(r => r.GetByIdAsync(COMPANY)).ReturnsAsync(new Company
        {
            CompanyId = COMPANY, Name = "Padaria Sol", OwnerUserId = newOwner, TimeZone = PlanFixture.TIME_ZONE
        });
        plan.Users.Setup(r => r.GetByIdAsync(newOwner))
            .ReturnsAsync(new User { UserId = newOwner, Name = "Bruno Costa", Email = "bruno@padaria.com" });

        await plan.ApplyRemoteAsync(payment.ProviderPaymentId!, GatewayCodes.STATUS_CONFIRMED);

        var email = plan.Enqueued.Should().ContainSingle().Which;
        email.To.Should().Be("bruno@padaria.com");
        email.Values["firstName"].Should().Be("Bruno");
    }

    [Fact]
    public async Task Payload_ShouldNotContainDocumentOrBillingData()
    {
        var plan = new PlanFixture().WithProvider();
        plan.WithProfile("cus_1");
        await plan.Service.ChangeAsync(COMPANY, OWNER,
            new PlanChangeInsertInfo { Plan = "business", BillingPeriod = "yearly", Payment = PlanFixture.Card() });

        var values = plan.Enqueued.Single().Values.Values.ToList();
        values.Should().NotContain(v => v.Contains(PlanFixture.VALID_CNPJ) || v.Contains("12.345.678")
            || v.Contains("financeiro@padaria.com") || v.Contains("Padaria Sol Ltda") || v.Contains("cus_1"));
    }
}
