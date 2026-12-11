using System.Text.Json;
using FluentAssertions;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.DTO.Plans;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Domain;

public class SubscriptionServiceTests
{
    private const long COMPANY = PlanFixture.COMPANY;
    private const long OWNER = PlanFixture.OWNER_USER;
    private const long EMPLOYEE = PlanFixture.EMPLOYEE_USER;
    private static readonly DateTime START = PlanFixture.START;

    private readonly PlanFixture _plan = new();
    private SubscriptionService Sut => _plan.Service;
    private CompanySubscription Subscription => _plan.Subscription;

    // ---------- Criação ----------

    [Fact]
    public async Task CreateFreeAsync_ShouldCreateFreeSubscriptionAndInitialChange()
    {
        var subscription = await Sut.CreateFreeAsync(50, START, OWNER);

        subscription.Plan.Should().Be(PlanCode.Free);
        subscription.BillingPeriod.Should().BeNull();
        subscription.CurrentPeriodEnd.Should().BeNull();
        _plan.Changes.Should().ContainSingle(c => c.CompanyId == 50 && c.Kind == PlanChangeKind.Initial
            && c.ToPlan == PlanCode.Free && c.PaymentResult == PaymentResult.NotApplicable && c.AmountCents == 0
            && c.ChangedByUserId == OWNER);
    }

    // ---------- Leitura (US2) ----------

    [Fact]
    public async Task GetOverviewAsync_ShouldReturnCatalogSubscriptionUsageAndSimulatedMode()
    {
        _plan.Members = 8;
        _plan.AddInvitation(maxUses: 2);

        var overview = await Sut.GetOverviewAsync(COMPANY, OWNER);

        overview.PaymentMode.Should().Be("simulated");
        overview.Plans.Select(p => p.Code).Should().Equal("free", "team", "business", "unlimited");
        overview.Plans[1].YearlyDiscountPercent.Should().Be(16.7);
        overview.Plans[3].MaxMembers.Should().BeNull();
        overview.Subscription.Plan.Should().Be("free");
        overview.Subscription.BillingPeriod.Should().BeNull();
        overview.Subscription.CurrentPeriodStart.Should().Be(new DateOnly(2026, 12, 2));
        overview.Subscription.CurrentPeriodEnd.Should().BeNull();
        overview.Subscription.ScheduledChange.Should().BeNull();
        overview.Usage.Should().BeEquivalentTo(new PlanUsageInfo { Members = 8, ReservedSeats = 2, Teams = 0, Positions = 1 });
        overview.Limits.Should().BeEquivalentTo(new PlanLimitsInfo { MaxTeams = 0, MaxMembers = 10, MaxPositions = 3 });
        overview.Plans.Select(p => p.MaxPositions).Should().Equal(3, 10, 25, null);
        overview.OverLimit.Should().BeFalse();
        overview.CanManage.Should().BeTrue();
    }

    [Fact]
    public async Task GetOverviewAsync_ShouldNotAllowManaging_WhenNotOwner()
    {
        (await Sut.GetOverviewAsync(COMPANY, EMPLOYEE)).CanManage.Should().BeFalse();
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldBeOverLimit_WhenFreeCompanyHas2TeamsAnd15Members()
    {
        _plan.Members = 15;
        _plan.Teams = 2;

        var summary = await Sut.GetSummaryAsync(COMPANY);

        summary.Code.Should().Be("free");
        summary.Name.Should().Be("Grátis");
        summary.BillingPeriod.Should().BeNull();
        summary.OverLimit.Should().BeTrue();
        summary.Usage.Members.Should().Be(15);
        summary.Usage.Teams.Should().Be(2);
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldNotCountReservedSeatsInOverLimit()
    {
        _plan.Members = 10;
        _plan.AddInvitation(maxUses: 3);

        (await Sut.GetSummaryAsync(COMPANY)).OverLimit.Should().BeFalse();
    }

    [Theory]
    [InlineData(BillingPeriod.Monthly, "monthly")]
    [InlineData(BillingPeriod.Yearly, "yearly")]
    public async Task GetSummaryAsync_ShouldReturnTheCurrentBillingPeriod_WhenOnAPaidPlan(BillingPeriod period, string expected)
    {
        _plan.OnPlan(PlanCode.Business, period);

        (await Sut.GetSummaryAsync(COMPANY)).BillingPeriod.Should().Be(expected);
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldReturnTheCurrentBillingPeriod_NotTheScheduledOne()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Yearly).Scheduled(PlanCode.Team, BillingPeriod.Monthly);

        var summary = await Sut.GetSummaryAsync(COMPANY);

        summary.BillingPeriod.Should().Be("yearly");
        summary.ScheduledChange!.BillingPeriod.Should().Be("monthly");
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldAlwaysSerializeBillingPeriod_EvenWhenNull()
    {
        var json = JsonSerializer.Serialize(await Sut.GetSummaryAsync(COMPANY));

        json.Should().Contain("\"billingPeriod\":null");
    }

    // ---------- Upgrade (US2) ----------

    [Fact]
    public async Task ChangeAsync_ShouldApplyImmediately_WhenUpgradingFromFreeToTeamYearly()
    {
        var result = await Sut.ChangeAsync(COMPANY, OWNER, PlanFixture.Change("team", "yearly"));

        result.Result.Should().Be("applied");
        Subscription.Plan.Should().Be(PlanCode.Team);
        Subscription.BillingPeriod.Should().Be(BillingPeriod.Yearly);
        Subscription.CurrentPeriodStart.Should().Be(START);
        Subscription.CurrentPeriodEnd.Should().Be(START.AddMonths(12));
        _plan.Charges.Should().ContainSingle(c => c.Plan == "team" && c.BillingPeriod == "yearly" && c.AmountCents == 39900);
        _plan.Changes.Should().ContainSingle(c => c.Kind == PlanChangeKind.Upgrade && c.FromPlan == PlanCode.Free
            && c.ToPlan == PlanCode.Team && c.ToBillingPeriod == BillingPeriod.Yearly && c.AmountCents == 39900
            && c.PaymentResult == PaymentResult.Approved && c.PaymentReference == "sim-1" && c.ChangedByUserId == OWNER);
        result.Overview!.Subscription.Plan.Should().Be("team");
        result.Overview.Subscription.BillingPeriod.Should().Be("yearly");
        result.Overview.Subscription.CurrentPeriodEnd.Should().Be(new DateOnly(2027, 12, 2));
        result.Overview.Limits.MaxTeams.Should().Be(5);
        _plan.Commits.Should().Be(1);
    }

    [Fact]
    public async Task ChangeAsync_ShouldBePeriodChangeAppliedImmediately_WhenMonthlyToYearlyOfTheSamePlan()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START.AddDays(-10));

        var result = await Sut.ChangeAsync(COMPANY, OWNER, PlanFixture.Change("team", "yearly"));

        result.Result.Should().Be("applied");
        Subscription.BillingPeriod.Should().Be(BillingPeriod.Yearly);
        Subscription.CurrentPeriodStart.Should().Be(START);
        _plan.Changes.Should().ContainSingle(c => c.Kind == PlanChangeKind.PeriodChange && c.AmountCents == 39900);
    }

    [Fact]
    public async Task ChangeAsync_ShouldKeepSubscriptionAndRecordDeclined_WhenPaymentIsDeclined()
    {
        _plan.Declines = true;

        var act = () => Sut.ChangeAsync(COMPANY, OWNER, PlanFixture.Change("business", "monthly"));

        var error = (await act.Should().ThrowAsync<PaymentRefusedException>()).Which;
        error.Code.Should().Be("payment_refused");
        error.Message.Should().Be("O cartão foi recusado. Use outro cartão.");
        Subscription.Plan.Should().Be(PlanCode.Free);
        Subscription.CurrentPeriodEnd.Should().BeNull();
        _plan.Changes.Should().ContainSingle(c => c.Kind == PlanChangeKind.Upgrade
            && c.PaymentResult == PaymentResult.Declined && c.ToPlan == PlanCode.Business && c.AmountCents == 9990);
        _plan.Commits.Should().Be(1, "a tentativa recusada fica no histórico");
    }

    [Fact]
    public async Task ChangeAsync_ShouldThrowValidationOnPlan_WhenSamePlanAndPeriod()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly);

        var act = () => Sut.ChangeAsync(COMPANY, OWNER, PlanFixture.Change("team", "monthly"));

        var error = (await act.Should().ThrowAsync<ValidationException>()).Which;
        error.Message.Should().Be("Este já é o seu plano.");
        error.Errors.Should().ContainSingle(e => e.Field == "plan");
        _plan.Charges.Should().BeEmpty();
        _plan.Rollbacks.Should().Be(1);
    }

    [Fact]
    public async Task ChangeAsync_ShouldThrowValidation_WhenFreeChoosesFree()
    {
        var act = () => Sut.ChangeAsync(COMPANY, OWNER, PlanFixture.Change("free", "monthly"));

        await act.Should().ThrowAsync<ValidationException>().WithMessage("Este já é o seu plano.");
    }

    [Theory]
    [InlineData("team", null, "billingPeriod")]
    [InlineData("team", "weekly", "billingPeriod")]
    [InlineData("gold", "monthly", "plan")]
    [InlineData(null, "monthly", "plan")]
    public async Task ChangeAsync_ShouldThrowValidation_WhenBodyIsInvalid(string? plan, string? period, string field)
    {
        var act = () => Sut.ChangeAsync(COMPANY, OWNER, PlanFixture.Change(plan!, period));

        (await act.Should().ThrowAsync<ValidationException>()).Which.Errors.Should().Contain(e => e.Field == field);
        _plan.Locks.Should().Be(0);
    }

    [Fact]
    public async Task ChangeAsync_ShouldThrowForbidden_WhenNotOwner()
    {
        var act = () => Sut.ChangeAsync(COMPANY, EMPLOYEE, PlanFixture.Change("team", "monthly"));

        await act.Should().ThrowAsync<ForbiddenException>();
        _plan.Charges.Should().BeEmpty();
    }

    [Fact]
    public async Task ChangeAsync_ShouldCancelScheduledChange_WhenUpgrading()
    {
        _plan.OnPlan(PlanCode.Business, BillingPeriod.Yearly, START.AddMonths(-3)).Scheduled(PlanCode.Team, BillingPeriod.Monthly);

        await Sut.ChangeAsync(COMPANY, OWNER, PlanFixture.Change("unlimited", "monthly"));

        Subscription.Plan.Should().Be(PlanCode.Unlimited);
        Subscription.HasScheduledChange.Should().BeFalse();
        Subscription.ScheduledByUserId.Should().BeNull();
    }

    // ---------- Downgrade (US3) ----------

    [Fact]
    public async Task ChangeAsync_ShouldBlockWithPositionsToRemove_WhenTeamWith6PositionsGoesToFree()
    {
        // US3 cenário 9: Equipe com 0 equipes, 8 colaboradores e 6 cargos → Grátis permite 3 cargos.
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly);
        _plan.Members = 8;
        _plan.Positions = 6;

        var act = () => Sut.ChangeAsync(COMPANY, OWNER, PlanFixture.Change("free"));

        var error = (await act.Should().ThrowAsync<PlanLimitException>()).Which;
        error.Code.Should().Be("plan_downgrade_blocked");
        error.Message.Should().Be("Exclua ou arquive 3 cargos para mudar para o plano Grátis.");
        error.Gap.Should().BeEquivalentTo(new DowngradeGapInfo
        {
            TeamsToRemove = 0, MembersToDeactivate = 0, SeatsInInvitations = 0, PositionsToRemove = 3
        });
        Subscription.HasScheduledChange.Should().BeFalse();
    }

    [Theory]
    [InlineData(0, 1, 0, 0, "Exclua ou arquive 1 cargo para mudar para o plano Grátis.")]
    [InlineData(2, 1, 0, 0, "Exclua 2 equipes e exclua ou arquive 1 cargo para mudar para o plano Grátis.")]
    [InlineData(0, 2, 3, 0, "Exclua ou arquive 2 cargos e desative 3 colaboradores para mudar para o plano Grátis.")]
    [InlineData(1, 4, 1, 2, "Exclua 1 equipe, exclua ou arquive 4 cargos e desative 1 colaborador ou revogue convites para mudar para o plano Grátis.")]
    public void DowngradeBlockedMessage_ShouldCombinePositionsWithTheOtherParts(
        int teams, int positions, int members, int seats, string expected)
    {
        var gap = new DowngradeGapInfo
        {
            TeamsToRemove = teams, PositionsToRemove = positions, MembersToDeactivate = members, SeatsInInvitations = seats
        };

        SubscriptionService.DowngradeBlockedMessage(gap, "Grátis").Should().Be(expected);
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldBeOverLimit_WhenFreeCompanyHas4Positions()
    {
        _plan.Positions = 4;

        var summary = await Sut.GetSummaryAsync(COMPANY);

        summary.OverLimit.Should().BeTrue();
        summary.Usage.Positions.Should().Be(4);
        summary.Limits.MaxPositions.Should().Be(3);
    }

    [Fact]
    public async Task GetOverviewAsync_ShouldUseTheScheduledPlanInMaxPositions()
    {
        _plan.OnPlan(PlanCode.Business, BillingPeriod.Yearly).Scheduled(PlanCode.Team, BillingPeriod.Monthly);
        _plan.Positions = 8;

        var overview = await Sut.GetOverviewAsync(COMPANY, OWNER);

        overview.Limits.MaxPositions.Should().Be(10);
        overview.Usage.Positions.Should().Be(8);
        overview.OverLimit.Should().BeFalse("overLimit compara com o plano atual (Empresa = 25)");
    }

    [Fact]
    public void PlanJson_ShouldSerializePositionFields()
    {
        var json = JsonSerializer.Serialize(new
        {
            usage = new PlanUsageInfo { Positions = 4 },
            limits = new PlanLimitsInfo(),
            gap = new DowngradeGapInfo { PositionsToRemove = 3 }
        });

        json.Should().Contain("\"positions\":4").And.Contain("\"maxPositions\":null").And.Contain("\"positionsToRemove\":3");
    }

    [Fact]
    public async Task ChangeAsync_ShouldBlockWithGap_WhenCompanyDoesNotFitTheTarget()
    {
        _plan.OnPlan(PlanCode.Business, BillingPeriod.Monthly);
        _plan.Teams = 7;
        _plan.Members = 40;

        var act = () => Sut.ChangeAsync(COMPANY, OWNER, PlanFixture.Change("team", "monthly"));

        var error = (await act.Should().ThrowAsync<PlanLimitException>()).Which;
        error.Code.Should().Be("plan_downgrade_blocked");
        error.Message.Should().Be("Exclua 2 equipes e desative 10 colaboradores para mudar para o plano Equipe.");
        error.Gap.Should().BeEquivalentTo(new DowngradeGapInfo { TeamsToRemove = 2, MembersToDeactivate = 10, SeatsInInvitations = 0, PositionsToRemove = 0 });
        Subscription.HasScheduledChange.Should().BeFalse();
        _plan.Changes.Should().BeEmpty();
    }

    [Fact]
    public async Task ChangeAsync_ShouldCountInvitationSeatsInGap_AndMentionInvitations()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly);
        _plan.Members = 9;
        _plan.AddInvitation(maxUses: 3);

        var act = () => Sut.ChangeAsync(COMPANY, OWNER, PlanFixture.Change("free"));

        var error = (await act.Should().ThrowAsync<PlanLimitException>()).Which;
        error.Gap!.MembersToDeactivate.Should().Be(2);
        error.Gap.SeatsInInvitations.Should().Be(3);
        error.Gap.TeamsToRemove.Should().Be(0);
        error.Message.Should().Be("Desative 2 colaboradores ou revogue convites para mudar para o plano Grátis.");
    }

    [Fact]
    public async Task ChangeAsync_ShouldScheduleForPeriodEnd_WhenCompanyFitsTheTarget()
    {
        _plan.OnPlan(PlanCode.Business, BillingPeriod.Yearly, START.AddMonths(-1));
        _plan.Members = 12;
        _plan.Teams = 3;

        var result = await Sut.ChangeAsync(COMPANY, OWNER, PlanFixture.Change("team", "monthly"));

        result.Result.Should().Be("scheduled");
        Subscription.Plan.Should().Be(PlanCode.Business, "o plano atual vale até o fim do período");
        Subscription.ScheduledPlan.Should().Be(PlanCode.Team);
        Subscription.ScheduledBillingPeriod.Should().Be(BillingPeriod.Monthly);
        Subscription.ScheduledByUserId.Should().Be(OWNER);
        _plan.Charges.Should().BeEmpty();
        _plan.Changes.Should().ContainSingle(c => c.Kind == PlanChangeKind.DowngradeScheduled && c.ToPlan == PlanCode.Team
            && c.PaymentResult == PaymentResult.NotApplicable && c.ChangedByUserId == OWNER
            && c.EffectiveAt == Subscription.CurrentPeriodEnd);
        result.Overview!.Subscription.ScheduledChange.Should().BeEquivalentTo(new ScheduledChangeInfo
        {
            Plan = "team", BillingPeriod = "monthly", EffectiveAt = new DateOnly(2027, 11, 2)
        });
        result.Overview.Limits.Should().BeEquivalentTo(new PlanLimitsInfo { MaxTeams = 5, MaxMembers = 30, MaxPositions = 10 });
        _plan.Members.Should().Be(12, "nada é desativado automaticamente");
    }

    [Fact]
    public async Task ChangeAsync_ShouldReplacePreviousSchedule_WhenChoosingAnotherLowerPlan()
    {
        _plan.OnPlan(PlanCode.Business, BillingPeriod.Monthly);

        await Sut.ChangeAsync(COMPANY, OWNER, PlanFixture.Change("team", "monthly"));
        await Sut.ChangeAsync(COMPANY, OWNER, PlanFixture.Change("free"));

        Subscription.ScheduledPlan.Should().Be(PlanCode.Free);
        Subscription.ScheduledBillingPeriod.Should().BeNull();
        _plan.Changes.Where(c => c.Kind == PlanChangeKind.DowngradeScheduled).Select(c => c.ToPlan)
            .Should().Equal(PlanCode.Team, PlanCode.Free);
    }

    [Fact]
    public async Task ChangeAsync_ShouldSchedule_WhenYearlyToMonthlyOfTheSamePlan()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Yearly);

        var result = await Sut.ChangeAsync(COMPANY, OWNER, PlanFixture.Change("team", "monthly"));

        result.Result.Should().Be("scheduled");
        Subscription.BillingPeriod.Should().Be(BillingPeriod.Yearly);
        Subscription.ScheduledPlan.Should().Be(PlanCode.Team);
        Subscription.ScheduledBillingPeriod.Should().Be(BillingPeriod.Monthly);
    }

    [Fact]
    public async Task CancelScheduledAsync_ShouldClearAndRecord_AndBeIdempotent()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Yearly).Scheduled(PlanCode.Free);

        await Sut.CancelScheduledAsync(COMPANY, OWNER);
        await Sut.CancelScheduledAsync(COMPANY, OWNER);

        Subscription.HasScheduledChange.Should().BeFalse();
        _plan.Changes.Should().ContainSingle(c => c.Kind == PlanChangeKind.DowngradeCanceled && c.ToPlan == PlanCode.Free
            && c.FromPlan == PlanCode.Team && c.ChangedByUserId == OWNER);
    }

    [Fact]
    public async Task CancelScheduledAsync_ShouldThrowForbidden_WhenNotOwner()
    {
        var act = () => Sut.CancelScheduledAsync(COMPANY, EMPLOYEE);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    // ---------- Virada de período (US3, R-03) ----------

    [Fact]
    public async Task Turnover_ShouldApplyScheduledFree_WithoutCharge()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Yearly, START).Scheduled(PlanCode.Free);
        var end = START.AddMonths(12);
        _plan.Now = end.AddMinutes(1);

        var overview = await Sut.GetOverviewAsync(COMPANY, OWNER);

        overview.Subscription.Plan.Should().Be("free");
        Subscription.CurrentPeriodStart.Should().Be(end);
        Subscription.CurrentPeriodEnd.Should().BeNull();
        Subscription.HasScheduledChange.Should().BeFalse();
        _plan.Charges.Should().BeEmpty();
        _plan.Changes.Should().ContainSingle(c => c.Kind == PlanChangeKind.DowngradeApplied && c.ToPlan == PlanCode.Free
            && c.AmountCents == 0 && c.PaymentResult == PaymentResult.NotApplicable && c.ChangedByUserId == null && c.CreatedAt == end);
        _plan.Commits.Should().Be(1, "a leitura aplica a virada numa transação curta");
    }

    [Fact]
    public async Task Turnover_ShouldChargeTheNewPaidPlan_WhenScheduledToPaidPlan()
    {
        _plan.OnPlan(PlanCode.Business, BillingPeriod.Monthly, START).Scheduled(PlanCode.Team, BillingPeriod.Yearly);
        var end = START.AddMonths(1);
        _plan.Now = end;

        await Sut.GetSummaryAsync(COMPANY);

        Subscription.Plan.Should().Be(PlanCode.Team);
        Subscription.BillingPeriod.Should().Be(BillingPeriod.Yearly);
        Subscription.CurrentPeriodStart.Should().Be(end);
        Subscription.CurrentPeriodEnd.Should().Be(end.AddMonths(12));
        _plan.Charges.Should().ContainSingle(c => c.Plan == "team" && c.AmountCents == 39900);
        _plan.Changes.Should().ContainSingle(c => c.Kind == PlanChangeKind.DowngradeApplied && c.PaymentResult == PaymentResult.Approved);
    }

    // 005 (R-06): a recusa na virada bloqueia a empresa em vez do fallback da 004 (Grátis se coubesse / mais um período).

    [Fact]
    public async Task Turnover_ShouldBlock_WhenScheduledPaidPlanIsDeclined_EvenIfCompanyFitsFree()
    {
        _plan.OnPlan(PlanCode.Business, BillingPeriod.Monthly, START).Scheduled(PlanCode.Team, BillingPeriod.Monthly);
        _plan.Members = 5;
        _plan.Declines = true;
        var end = START.AddMonths(1);
        _plan.Now = end.AddHours(1);

        var summary = await Sut.GetSummaryAsync(COMPANY);

        Subscription.Plan.Should().Be(PlanCode.Business, "nada muda de plano automaticamente");
        Subscription.CurrentPeriodEnd.Should().Be(end, "a vigência não avança sem pagamento");
        Subscription.BlockedAt.Should().Be(end);
        Subscription.ScheduledPlan.Should().Be(PlanCode.Team, "o agendamento segue valendo para quando pagar");
        summary.Blocked.Should().BeTrue();
        _plan.Changes.Select(c => (c.Kind, c.ToPlan, c.PaymentResult)).Should().Equal(
            (PlanChangeKind.DowngradeApplied, PlanCode.Team, PaymentResult.Declined),
            (PlanChangeKind.Blocked, PlanCode.Business, PaymentResult.NotApplicable));
    }

    [Fact]
    public async Task Turnover_ShouldBlockInsteadOfExtending_WhenRenewalIsDeclined()
    {
        _plan.OnPlan(PlanCode.Business, BillingPeriod.Monthly, START);
        _plan.Teams = 3;
        _plan.Declines = true;
        var end = START.AddMonths(1);
        _plan.Now = end.AddHours(1);

        await Sut.GetSummaryAsync(COMPANY);
        await Sut.GetSummaryAsync(COMPANY);

        Subscription.Plan.Should().Be(PlanCode.Business);
        Subscription.CurrentPeriodEnd.Should().Be(end);
        Subscription.IsBlocked.Should().BeTrue();
        _plan.Charges.Should().ContainSingle("bloqueada, a leitura não cobra de novo");
        _plan.Changes.Select(c => c.Kind).Should().Equal(PlanChangeKind.Renewal, PlanChangeKind.Blocked);
        _plan.Changes[0].PaymentResult.Should().Be(PaymentResult.Declined);
        _plan.Changes[1].PaymentId.Should().Be(_plan.Payments.Single().PaymentId);
    }

    [Fact]
    public async Task Turnover_ShouldRenewFromPreviousEnd_WhenThereIsNoSchedule()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START);
        var end = START.AddMonths(1);
        _plan.Now = end.AddDays(3);

        await Sut.GetOverviewAsync(COMPANY, OWNER);

        Subscription.Plan.Should().Be(PlanCode.Team);
        Subscription.CurrentPeriodStart.Should().Be(end);
        Subscription.CurrentPeriodEnd.Should().Be(end.AddMonths(1));
        _plan.Changes.Should().ContainSingle(c => c.Kind == PlanChangeKind.Renewal && c.AmountCents == 3990
            && c.PaymentResult == PaymentResult.Approved && c.ChangedByUserId == null && c.CreatedAt == end);
    }

    [Fact]
    public async Task Turnover_ShouldRecordOneRenewalPerPeriod_WhenSeveralPeriodsExpired()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START);
        _plan.Now = START.AddMonths(3).AddDays(1);

        await Sut.GetSummaryAsync(COMPANY);

        _plan.Changes.Where(c => c.Kind == PlanChangeKind.Renewal).Select(c => c.CreatedAt)
            .Should().Equal(START.AddMonths(1), START.AddMonths(2), START.AddMonths(3));
        Subscription.CurrentPeriodEnd.Should().Be(START.AddMonths(4));
    }

    [Fact]
    public async Task Turnover_ShouldNotRun_WhenPeriodHasNotEnded()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START);
        _plan.Now = START.AddMonths(1).AddSeconds(-1);

        await Sut.GetSummaryAsync(COMPANY);

        _plan.Changes.Should().BeEmpty();
        _plan.Locks.Should().Be(0, "sem período vencido a leitura não trava");
    }

    // ---------- Histórico ----------

    [Fact]
    public async Task ListHistoryAsync_ShouldReturnMostRecentFirstWithNames()
    {
        await Sut.ChangeAsync(COMPANY, OWNER, PlanFixture.Change("team", "monthly"));
        _plan.Now = START.AddDays(1);
        await Sut.ChangeAsync(COMPANY, OWNER, PlanFixture.Change("team", "yearly"));

        var history = await Sut.ListHistoryAsync(COMPANY, OWNER);

        history.Select(h => h.Kind).Should().Equal("periodChange", "upgrade");
        history[1].Should().BeEquivalentTo(new PlanChangeInfo
        {
            Kind = "upgrade", FromPlan = "free", FromBillingPeriod = null, ToPlan = "team", ToBillingPeriod = "monthly",
            AmountCents = 3990, PaymentResult = "approved", ChangedBy = "Ana Silva", CreatedAt = START
        });
    }

    [Fact]
    public async Task ChangeAsync_ShouldNotSetEffectiveAt_OnImmediateChangesNorOnCancel()
    {
        await Sut.ChangeAsync(COMPANY, OWNER, PlanFixture.Change("business", "monthly"));
        await Sut.ChangeAsync(COMPANY, OWNER, PlanFixture.Change("team", "monthly"));
        await Sut.CancelScheduledAsync(COMPANY, OWNER);

        _plan.Changes.Where(c => c.Kind != PlanChangeKind.DowngradeScheduled).Should().OnlyContain(c => c.EffectiveAt == null);
        _plan.Changes.Should().ContainSingle(c => c.Kind == PlanChangeKind.DowngradeScheduled && c.EffectiveAt != null);
    }

    [Fact]
    public async Task ListHistoryAsync_ShouldFillEffectiveAtOnlyOnDowngradeScheduled_InTheCompanyTimeZone()
    {
        // Vigência de 2026-12-02 01:00 UTC a 2027-01-02 01:00 UTC = 2027-01-01 22:00 em São Paulo.
        _plan.OnPlan(PlanCode.Business, BillingPeriod.Monthly, new DateTime(2026, 12, 2, 1, 0, 0, DateTimeKind.Utc));
        await Sut.ChangeAsync(COMPANY, OWNER, PlanFixture.Change("team", "monthly"));
        _plan.Now = START.AddMinutes(1);
        await Sut.CancelScheduledAsync(COMPANY, OWNER);

        var history = await Sut.ListHistoryAsync(COMPANY, OWNER);

        history.Select(h => h.Kind).Should().Equal("downgradeCanceled", "downgradeScheduled");
        history[0].EffectiveAt.Should().BeNull();
        history[1].EffectiveAt.Should().Be(new DateOnly(2027, 1, 1));
    }

    [Fact]
    public async Task ListHistoryAsync_ShouldReturnNullEffectiveAt_ForLegacyScheduledRecordsWithoutIt()
    {
        _plan.Changes.Add(new PlanChange
        {
            PlanChangeId = 1, CompanyId = COMPANY, Kind = PlanChangeKind.DowngradeScheduled, FromPlan = PlanCode.Team,
            FromBillingPeriod = BillingPeriod.Monthly, ToPlan = PlanCode.Free, CreatedAt = START, EffectiveAt = null
        });

        (await Sut.ListHistoryAsync(COMPANY, OWNER)).Single().EffectiveAt.Should().BeNull();
    }

    [Fact]
    public void PlanChangeInfo_ShouldAlwaysSerializeEffectiveAt_AsDateOrNull()
    {
        var scheduled = JsonSerializer.Serialize(new PlanChangeInfo { Kind = "downgradeScheduled", EffectiveAt = new DateOnly(2027, 12, 2) });
        var upgrade = JsonSerializer.Serialize(new PlanChangeInfo { Kind = "upgrade" });

        scheduled.Should().Contain("\"effectiveAt\":\"2027-12-02\"");
        upgrade.Should().Contain("\"effectiveAt\":null");
    }

    [Fact]
    public async Task ListHistoryAsync_ShouldThrowForbidden_WhenNotOwner()
    {
        var act = () => Sut.ListHistoryAsync(COMPANY, EMPLOYEE);

        await act.Should().ThrowAsync<ForbiddenException>();
    }
}
