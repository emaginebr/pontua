using System.Reflection;
using FluentAssertions;
using Moq;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Services;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Domain;

/// <summary>Regras de checagem de data-model.md (criar equipe, gerar/aceitar convite, reativar) com a assinatura travada.</summary>
public class PlanLimitGuardTests
{
    private const long COMPANY = PlanFixture.COMPANY;
    private readonly PlanFixture _plan = new();

    [Fact]
    public async Task Guard_ShouldRequireAnOpenTransaction()
    {
        var act = () => _plan.Guard.EnsureCanAddTeamAsync(COMPANY);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task EnsureCanAddTeamAsync_ShouldRefuse_WhenPlanIsFree()
    {
        var act = () => _plan.InTransactionAsync(() => _plan.Guard.EnsureCanAddTeamAsync(COMPANY));

        var error = (await act.Should().ThrowAsync<PlanLimitException>()).Which;
        error.Code.Should().Be("plan_limit_teams");
        error.Message.Should().Be("Seu plano não permite criar equipes.");
        _plan.Locks.Should().Be(1, "a checagem trava a assinatura (FOR UPDATE)");
    }

    [Fact]
    public async Task EnsureCanAddTeamAsync_ShouldAllowTheFifthAndRefuseTheSixth_WhenPlanIsTeam()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly);
        _plan.Teams = 4;
        await _plan.InTransactionAsync(() => _plan.Guard.EnsureCanAddTeamAsync(COMPANY));

        _plan.Teams = 5;
        var act = () => _plan.InTransactionAsync(() => _plan.Guard.EnsureCanAddTeamAsync(COMPANY));

        (await act.Should().ThrowAsync<PlanLimitException>())
            .Which.Message.Should().Be("Seu plano permite até 5 equipes.");
    }

    [Fact]
    public async Task EnsureCanAddMembersAsync_ShouldAllow29Of30_AndRefuse30Of30()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Yearly);
        _plan.Members = 29;
        await _plan.InTransactionAsync(() => _plan.Guard.EnsureCanAddMembersAsync(COMPANY, 1));

        _plan.Members = 30;
        var act = () => _plan.InTransactionAsync(() => _plan.Guard.EnsureCanAddMembersAsync(COMPANY, 1));

        var error = (await act.Should().ThrowAsync<PlanLimitException>()).Which;
        error.Code.Should().Be("plan_limit_members");
        error.Message.Should().Be("Seu plano permite até 30 colaboradores.");
    }

    [Fact]
    public async Task EnsureCanAddMembersAsync_ShouldRefuse_WhenInvitationHasMoreSeatsThanAreFree()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly);
        _plan.Members = 28;
        await _plan.InTransactionAsync(() => _plan.Guard.EnsureCanAddMembersAsync(COMPANY, 2));

        var act = () => _plan.InTransactionAsync(() => _plan.Guard.EnsureCanAddMembersAsync(COMPANY, 3));

        await act.Should().ThrowAsync<PlanLimitException>();
    }

    [Fact]
    public async Task EnsureCanAddMembersAsync_ShouldCountSeatsReservedInActiveInvitations()
    {
        _plan.Members = 8;
        _plan.AddInvitation(maxUses: 3, accepted: 1); // 2 vagas reservadas
        _plan.AddInvitation(maxUses: 5, revokedAt: _plan.Now.AddDays(-1)); // revogado: não reserva
        _plan.AddInvitation(maxUses: 5, expiresAt: _plan.Now.AddMinutes(-1)); // expirado: não reserva

        var act = () => _plan.InTransactionAsync(() => _plan.Guard.EnsureCanAddMembersAsync(COMPANY, 1));

        (await act.Should().ThrowAsync<PlanLimitException>())
            .Which.Message.Should().Be("Seu plano permite até 10 colaboradores.");
    }

    [Fact]
    public async Task EnsureCanAcceptAsync_ShouldDiscountTheSeatsOfTheOwnInvitation()
    {
        _plan.Members = 9;
        var invitation = _plan.AddInvitation(maxUses: 1);

        await _plan.InTransactionAsync(() => _plan.Guard.EnsureCanAcceptAsync(COMPANY, invitation));
    }

    [Fact]
    public async Task EnsureCanAcceptAsync_ShouldRefuseWithGuestMessage_WhenCompanyLostTheSeat()
    {
        _plan.Members = 9;
        var invitation = _plan.AddInvitation(maxUses: 1);
        _plan.AddInvitation(maxUses: 1); // outra vaga reservada já ocupa o limite

        var act = () => _plan.InTransactionAsync(() => _plan.Guard.EnsureCanAcceptAsync(COMPANY, invitation));

        var error = (await act.Should().ThrowAsync<PlanLimitException>()).Which;
        error.Code.Should().Be("plan_limit_members");
        error.Message.Should().Be("Esta empresa atingiu o limite de colaboradores do plano. Fale com o responsável da empresa.");
    }

    [Fact]
    public async Task EnsureCanAcceptAsync_ShouldRefuseExhaustedInvitation_ReadingTheCountUnderTheLock()
    {
        var invitation = _plan.AddInvitation(maxUses: 2, accepted: 1);
        var stale = new Pontua.Domain.Models.Invitation { InvitationId = invitation.InvitationId, MaxUses = 2, AcceptedCount = 0 };
        invitation.AcceptedCount = 2; // aceite concorrente já confirmado

        var act = () => _plan.InTransactionAsync(() => _plan.Guard.EnsureCanAcceptAsync(COMPANY, stale));

        var error = (await act.Should().ThrowAsync<BusinessRuleException>()).Which;
        error.Should().NotBeOfType<PlanLimitException>();
        error.Message.Should().Be("Este convite já foi usado por todas as pessoas previstas.");
    }

    [Fact]
    public async Task Guard_ShouldNeverRefuse_WhenPlanIsUnlimited()
    {
        _plan.OnPlan(PlanCode.Unlimited, BillingPeriod.Monthly);
        _plan.Members = 5000;
        _plan.Teams = 800;
        var invitation = _plan.AddInvitation(maxUses: 500);

        _plan.Positions = 3000;

        await _plan.InTransactionAsync(async () =>
        {
            await _plan.Guard.EnsureCanAddTeamAsync(COMPANY);
            await _plan.Guard.EnsureCanAddMembersAsync(COMPANY, 500);
            await _plan.Guard.EnsureCanAcceptAsync(COMPANY, invitation);
            await _plan.Guard.EnsureCanAddPositionAsync(COMPANY);
        });
    }

    [Fact]
    public async Task Guard_ShouldUseTheScheduledChangeMessage_WhenTheLimitComesFromTheSchedule()
    {
        _plan.OnPlan(PlanCode.Business, BillingPeriod.Yearly).Scheduled(PlanCode.Team, BillingPeriod.Monthly);
        _plan.Members = 30;
        _plan.Teams = 5;

        var members = () => _plan.InTransactionAsync(() => _plan.Guard.EnsureCanAddMembersAsync(COMPANY, 1));
        var teams = () => _plan.InTransactionAsync(() => _plan.Guard.EnsureCanAddTeamAsync(COMPANY));

        (await members.Should().ThrowAsync<PlanLimitException>())
            .Which.Message.Should().Be("A troca agendada para o plano Equipe permite até 30 colaboradores.");
        (await teams.Should().ThrowAsync<PlanLimitException>())
            .Which.Message.Should().Be("A troca agendada para o plano Equipe permite até 5 equipes.");
    }

    [Fact]
    public async Task Guard_ShouldApplyPendingPeriodTurnover_BeforeChecking()
    {
        // Equipe mensal vencido com troca agendada para o Grátis: a virada acontece na checagem.
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, PlanFixture.START.AddMonths(-2)).Scheduled(PlanCode.Free);
        _plan.Teams = 0;

        var act = () => _plan.InTransactionAsync(() => _plan.Guard.EnsureCanAddTeamAsync(COMPANY));

        (await act.Should().ThrowAsync<PlanLimitException>()).Which.Message.Should().Be("Seu plano não permite criar equipes.");
        _plan.Subscription.Plan.Should().Be(PlanCode.Free);
    }

    [Theory]
    [InlineData(typeof(PunchService))]
    [InlineData(typeof(ApprovalService))]
    [InlineData(typeof(TeamOverviewService))]
    public void ServicesThatDoNotIncreaseUsage_ShouldNotDependOnTheGuard(Type service)
    {
        // FR-011: marcar ponto e aprovar continuam permitidos acima do limite. O PositionService passou a usar o guard
        // só para criar e desarquivar cargo (R-13); editar e excluir cargo seguem livres (PositionServiceTests).
        service.GetConstructors(BindingFlags.Public | BindingFlags.Instance)
            .SelectMany(c => c.GetParameters())
            .Select(p => p.ParameterType)
            .Should().NotContain(typeof(IPlanLimitGuard));
    }

    // ---------------------------------------------------------------- Cargos (adendo, R-13)

    [Fact]
    public async Task EnsureCanAddPositionAsync_ShouldAllowTheThirdAndRefuseTheFourth_WhenPlanIsFree()
    {
        _plan.Positions = 2;
        await _plan.InTransactionAsync(() => _plan.Guard.EnsureCanAddPositionAsync(COMPANY));

        _plan.Positions = 3;
        var act = () => _plan.InTransactionAsync(() => _plan.Guard.EnsureCanAddPositionAsync(COMPANY));

        var error = (await act.Should().ThrowAsync<PlanLimitException>()).Which;
        error.Code.Should().Be("plan_limit_positions");
        error.Message.Should().Be("Seu plano permite até 3 cargos.");
        _plan.Locks.Should().Be(2, "cada checagem trava a assinatura (FOR UPDATE)");
    }

    [Theory]
    [InlineData(PlanCode.Team, 10)]
    [InlineData(PlanCode.Business, 25)]
    public async Task EnsureCanAddPositionAsync_ShouldUseTheLimitOfThePlan(PlanCode plan, int max)
    {
        _plan.OnPlan(plan, BillingPeriod.Monthly);
        _plan.Positions = max - 1;
        await _plan.InTransactionAsync(() => _plan.Guard.EnsureCanAddPositionAsync(COMPANY));

        _plan.Positions = max;
        var act = () => _plan.InTransactionAsync(() => _plan.Guard.EnsureCanAddPositionAsync(COMPANY));

        (await act.Should().ThrowAsync<PlanLimitException>()).Which.Message.Should().Be($"Seu plano permite até {max} cargos.");
    }

    [Fact]
    public async Task EnsureCanAddPositionAsync_ShouldCountOnlyActivePositions()
    {
        // A contagem vem do repositório (archived_at is null): 2 ativos + arquivados quaisquer → ainda cabe 1 no Grátis.
        _plan.Positions = 2;

        await _plan.InTransactionAsync(() => _plan.Guard.EnsureCanAddPositionAsync(COMPANY));

        _plan.Repository.Verify(r => r.CountActivePositionsAsync(COMPANY), Times.Once);
    }

    [Fact]
    public async Task EnsureCanAddPositionAsync_ShouldUseTheScheduledChangeMessage_WhenTheLimitComesFromTheSchedule()
    {
        _plan.OnPlan(PlanCode.Business, BillingPeriod.Yearly).Scheduled(PlanCode.Team, BillingPeriod.Monthly);
        _plan.Positions = 10;

        var act = () => _plan.InTransactionAsync(() => _plan.Guard.EnsureCanAddPositionAsync(COMPANY));

        var error = (await act.Should().ThrowAsync<PlanLimitException>()).Which;
        error.Code.Should().Be("plan_limit_positions");
        error.Message.Should().Be("A troca agendada para o plano Equipe permite até 10 cargos.");
    }

    [Fact]
    public async Task EnsureCanAddPositionAsync_ShouldRequireAnOpenTransaction()
    {
        var act = () => _plan.Guard.EnsureCanAddPositionAsync(COMPANY);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }
}
