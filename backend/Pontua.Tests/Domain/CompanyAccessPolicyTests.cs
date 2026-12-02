using FluentAssertions;
using Moq;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.Infra.Interfaces.Repository;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Domain;

/// <summary>Política de acesso por equipe (R-06 da 003) com equipes em memória.</summary>
public class CompanyAccessPolicyTests
{
    private const long COMPANY = 3;
    private const long OTHER_COMPANY = 4;

    private const long OWNER_USER = 7;
    private const long MANAGER_USER = 8;
    private const long EMPLOYEE_USER = 9;
    private const long INACTIVE_USER = 10;
    private const long OUTSIDER_USER = 11;
    private const long CO_MANAGER_USER = 12;
    private const long CASHIER_USER = 13;
    private const long DIRECTOR_USER = 14;

    private const long OWNER_MEMBER = 20;
    private const long MANAGER_MEMBER = 21;
    private const long EMPLOYEE_MEMBER = 22;
    private const long INACTIVE_MEMBER = 23;
    private const long CO_MANAGER_MEMBER = 24;
    private const long CASHIER_MEMBER = 25;
    private const long DIRECTOR_MEMBER = 26;

    private const long SUPORTE = 60;
    private const long VENDAS = 61;

    private const long ATENDENTE = 40;
    private const long DIRETORIA = 41;

    /// <summary>25/11/2026 15:00 em São Paulo.</summary>
    private static readonly DateTime NOW = new(2026, 11, 25, 18, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly TODAY = new(2026, 11, 25);

    private readonly Mock<ICompanyRepository<Company>> _companies = new();
    private readonly Mock<IMemberRepository<Member, MemberPosition>> _members = new();
    private readonly Mock<IScheduleRepository<Schedule>> _schedules = new();
    private readonly Mock<IClock> _clock = new();
    private readonly List<Schedule> _scheduleStore = new();
    private readonly Dictionary<long, long> _positions = new();
    private readonly TeamStore _teams = new();
    private readonly CompanyAccessPolicy _sut;

    public CompanyAccessPolicyTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(NOW);
        _companies.Setup(r => r.GetByIdAsync(COMPANY))
            .ReturnsAsync(new Company { CompanyId = COMPANY, Name = "Padaria Sol", OwnerUserId = OWNER_USER });

        SetupMember(OWNER_MEMBER, OWNER_USER);
        SetupMember(MANAGER_MEMBER, MANAGER_USER);
        SetupMember(EMPLOYEE_MEMBER, EMPLOYEE_USER);
        SetupMember(INACTIVE_MEMBER, INACTIVE_USER, MemberStatus.Inactive);
        SetupMember(CO_MANAGER_MEMBER, CO_MANAGER_USER);
        SetupMember(CASHIER_MEMBER, CASHIER_USER);
        SetupMember(DIRECTOR_MEMBER, DIRECTOR_USER, positionId: DIRETORIA);
        _members.Setup(r => r.GetPositionIdOnAsync(It.IsAny<long>(), It.IsAny<DateOnly>()))
            .ReturnsAsync((long id, DateOnly _) => _positions.TryGetValue(id, out var p) ? p : null);

        // Suporte: gerentes João (MANAGER) e Bia (CO_MANAGER, também colaboradora); colaborador EMPLOYEE.
        // Vendas: colaborador CASHIER, sem gerente.
        _teams.AddTeam(SUPORTE, COMPANY, "Suporte");
        _teams.AddTeam(VENDAS, COMPANY, "Vendas");
        _teams.AddManager(SUPORTE, MANAGER_MEMBER);
        _teams.AddManager(SUPORTE, CO_MANAGER_MEMBER);
        _teams.AddCollaborator(SUPORTE, EMPLOYEE_MEMBER);
        _teams.AddCollaborator(SUPORTE, CO_MANAGER_MEMBER);
        _teams.AddCollaborator(VENDAS, CASHIER_MEMBER);

        // Atendente registra ponto; Diretoria deixou de registrar a partir de hoje.
        _scheduleStore.Add(ScheduleFactory.Create(ScheduleFactory.DefaultWeekly(), COMPANY, ATENDENTE, null, TODAY.AddDays(-30), OWNER_USER, NOW));
        _scheduleStore.Add(ScheduleFactory.Create(ScheduleFactory.DefaultWeekly(), COMPANY, DIRETORIA, null, TODAY.AddDays(-30), OWNER_USER, NOW));
        _scheduleStore.Add(ScheduleFactory.NoPunch(COMPANY, DIRETORIA, TODAY, OWNER_USER, NOW));

        _sut = TestAccessPolicy.Create(_companies.Object, _members.Object, _teams, _schedules, new CompanyClock(_clock.Object), () => _scheduleStore);
    }

    private void SetupMember(long memberId, long userId, MemberStatus status = MemberStatus.Active, long positionId = ATENDENTE)
    {
        var member = new Member { MemberId = memberId, CompanyId = COMPANY, UserId = userId, Status = status };
        _members.Setup(r => r.GetByCompanyAndUserAsync(COMPANY, userId)).ReturnsAsync(member);
        _members.Setup(r => r.GetByIdAsync(COMPANY, memberId)).ReturnsAsync(member);
        _positions[memberId] = positionId;
    }

    // ---------- Contexto ----------

    [Fact]
    public async Task RequireMemberAsync_ShouldThrowNotFound_WhenUserHasNoLinkWithCompany()
    {
        var act = () => _sut.RequireMemberAsync(COMPANY, OUTSIDER_USER);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task RequireMemberAsync_ShouldThrowNotFound_WhenMemberIsInactive()
    {
        var act = () => _sut.RequireMemberAsync(COMPANY, INACTIVE_USER);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task RequireMemberAsync_ShouldThrowNotFound_WhenCompanyDoesNotExist()
    {
        var act = () => _sut.RequireMemberAsync(OTHER_COMPANY, OWNER_USER);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task GetContextAsync_ShouldReturnInactiveContext_WhenUserHasNoLink()
    {
        var context = await _sut.GetContextAsync(COMPANY, OUTSIDER_USER);

        context.IsActive.Should().BeFalse();
        context.MemberId.Should().BeNull();
        context.IsOwner.Should().BeFalse();
        context.CanSuperviseAnyone.Should().BeFalse();
    }

    [Fact]
    public async Task GetContextAsync_ShouldFillOwnerFlags_WhenUserIsTheOwner()
    {
        var context = await _sut.GetContextAsync(COMPANY, OWNER_USER);

        context.IsActive.Should().BeTrue();
        context.IsOwner.Should().BeTrue();
        context.MemberId.Should().Be(OWNER_MEMBER);
        context.ManagedTeamIds.Should().BeEmpty();
        context.CanSuperviseAnyone.Should().BeTrue();
    }

    [Fact]
    public async Task GetContextAsync_ShouldLoadManagedTeams_WhenMemberManagesATeam()
    {
        var context = await _sut.GetContextAsync(COMPANY, MANAGER_USER);

        context.IsOwner.Should().BeFalse();
        context.ManagedTeamIds.Should().Equal(SUPORTE);
        context.TeamIds.Should().BeEmpty();
        context.ManagesTeams.Should().BeTrue();
        context.CanSuperviseAnyone.Should().BeTrue();
    }

    [Fact]
    public async Task GetContextAsync_ShouldLoadCollaboratorTeams_WhenMemberIsCommon()
    {
        var context = await _sut.GetContextAsync(COMPANY, EMPLOYEE_USER);

        context.TeamIds.Should().Equal(SUPORTE);
        context.ManagedTeamIds.Should().BeEmpty();
        context.CanSuperviseAnyone.Should().BeFalse();
    }

    [Fact]
    public async Task GetContextAsync_ShouldIgnoreDeletedTeamsAndRemovedLinks()
    {
        _teams.Teams.Single(t => t.TeamId == SUPORTE).Delete(OWNER_USER, NOW);

        var manager = await _sut.GetContextAsync(COMPANY, MANAGER_USER);
        var employee = await _sut.GetContextAsync(COMPANY, EMPLOYEE_USER);

        manager.ManagedTeamIds.Should().BeEmpty();
        manager.CanSuperviseAnyone.Should().BeFalse();
        employee.TeamIds.Should().BeEmpty();
    }

    [Fact]
    public async Task GetContextAsync_ShouldReportRecordsPunchesToday_FromCurrentPositionVersion()
    {
        var director = await _sut.GetContextAsync(COMPANY, DIRECTOR_USER);
        var employee = await _sut.GetContextAsync(COMPANY, EMPLOYEE_USER);

        director.RecordsPunchesToday.Should().BeFalse();
        employee.RecordsPunchesToday.Should().BeTrue();
    }

    [Fact]
    public async Task GetContextAsync_ShouldReportRecordsPunchesToday_WhenMemberHasNoPosition()
    {
        _positions.Remove(EMPLOYEE_MEMBER);

        var context = await _sut.GetContextAsync(COMPANY, EMPLOYEE_USER);

        context.RecordsPunchesToday.Should().BeTrue();
    }

    [Fact]
    public async Task RequireOwnerAsync_ShouldThrowForbidden_WhenMemberIsNotTheOwner()
    {
        var act = () => _sut.RequireOwnerAsync(COMPANY, EMPLOYEE_USER);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task RequireOwnerAsync_ShouldThrowForbidden_WhenMemberIsOnlyATeamManager()
    {
        var act = () => _sut.RequireOwnerAsync(COMPANY, MANAGER_USER);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task RequireOwnerAsync_ShouldReturnContext_WhenUserIsTheOwner()
    {
        var context = await _sut.RequireOwnerAsync(COMPANY, OWNER_USER);

        context.RequireOwner().Should().Be(OWNER_MEMBER);
    }

    // ---------- Supervisão ----------

    [Theory]
    [InlineData(EMPLOYEE_MEMBER)]
    [InlineData(CASHIER_MEMBER)]
    [InlineData(MANAGER_MEMBER)]
    [InlineData(OWNER_MEMBER)]
    [InlineData(INACTIVE_MEMBER)]
    public async Task RequireCanSuperviseAsync_ShouldAllow_WhenCallerIsTheOwner(long target)
    {
        var context = await _sut.RequireOwnerAsync(COMPANY, OWNER_USER);

        var act = () => _sut.RequireCanSuperviseAsync(context, target);

        await act.Should().NotThrowAsync();
    }

    [Theory]
    [InlineData(EMPLOYEE_MEMBER)]
    [InlineData(CO_MANAGER_MEMBER)]
    public async Task RequireCanSuperviseAsync_ShouldAllow_WhenTargetIsCollaboratorOfManagedTeam(long target)
    {
        var context = await _sut.RequireMemberAsync(COMPANY, MANAGER_USER);

        var act = () => _sut.RequireCanSuperviseAsync(context, target);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task RequireCanSuperviseAsync_ShouldThrowForbidden_WhenTargetIsInAnotherTeam()
    {
        var context = await _sut.RequireMemberAsync(COMPANY, MANAGER_USER);

        var act = () => _sut.RequireCanSuperviseAsync(context, CASHIER_MEMBER);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task CanSuperviseAsync_ShouldUseCurrentMembership_WhenTargetLeftTheTeam()
    {
        var context = await _sut.RequireMemberAsync(COMPANY, MANAGER_USER);
        (await _sut.CanSuperviseAsync(context, EMPLOYEE_MEMBER)).Should().BeTrue();

        _teams.Collaborators.Single(l => l.MemberId == EMPLOYEE_MEMBER).Remove(OWNER_USER, NOW);

        (await _sut.CanSuperviseAsync(context, EMPLOYEE_MEMBER)).Should().BeFalse();
    }

    [Fact]
    public async Task CanSuperviseAsync_ShouldAllowManagersOfBothTeams_WhenTargetIsCollaboratorOfTwoTeams()
    {
        // Caixa (Vendas) também entra em Suporte; Vendas ganha o gerente Diretor.
        _teams.AddCollaborator(SUPORTE, CASHIER_MEMBER);
        _teams.AddManager(VENDAS, DIRECTOR_MEMBER);
        var suporteManager = await _sut.RequireMemberAsync(COMPANY, MANAGER_USER);
        var vendasManager = await _sut.RequireMemberAsync(COMPANY, DIRECTOR_USER);

        (await _sut.CanSuperviseAsync(suporteManager, CASHIER_MEMBER)).Should().BeTrue();
        (await _sut.CanSuperviseAsync(vendasManager, CASHIER_MEMBER)).Should().BeTrue();
        (await _sut.CanSuperviseAsync(vendasManager, EMPLOYEE_MEMBER)).Should().BeFalse("Employee é só de Suporte");
    }

    [Fact]
    public async Task RequireCanSuperviseAsync_ShouldThrowForbidden_WhenCallerIsCommonMember()
    {
        var context = await _sut.RequireMemberAsync(COMPANY, EMPLOYEE_USER);

        var act = () => _sut.RequireCanSuperviseAsync(context, CASHIER_MEMBER);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task RequireCanSuperviseAsync_ShouldThrowNotFound_WhenTargetIsNotInTheCompany()
    {
        var context = await _sut.RequireOwnerAsync(COMPANY, OWNER_USER);

        var act = () => _sut.RequireCanSuperviseAsync(context, 999);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task RequireCanSuperviseAsync_ShouldThrowNotFound_WhenCallerHasNoActiveLink()
    {
        var context = await _sut.GetContextAsync(COMPANY, OUTSIDER_USER);

        var act = () => _sut.RequireCanSuperviseAsync(context, EMPLOYEE_MEMBER);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task SupervisedMemberIdsAsync_ShouldReturnNull_ForTheOwner()
    {
        var context = await _sut.RequireOwnerAsync(COMPANY, OWNER_USER);

        (await _sut.SupervisedMemberIdsAsync(context)).Should().BeNull();
    }

    [Fact]
    public async Task SupervisedMemberIdsAsync_ShouldReturnCollaboratorsOfManagedTeams_ForAManager()
    {
        var context = await _sut.RequireMemberAsync(COMPANY, MANAGER_USER);

        (await _sut.SupervisedMemberIdsAsync(context)).Should().BeEquivalentTo(new[] { EMPLOYEE_MEMBER, CO_MANAGER_MEMBER });
    }

    [Fact]
    public async Task SupervisedMemberIdsAsync_ShouldBeEmpty_ForACommonMember()
    {
        var context = await _sut.RequireMemberAsync(COMPANY, EMPLOYEE_USER);

        (await _sut.SupervisedMemberIdsAsync(context)).Should().BeEmpty();
    }

    // ---------- Gerência da equipe ----------

    [Fact]
    public async Task RequireManagesTeamAsync_ShouldReturnTeam_WhenCallerIsOwnerOrManager()
    {
        var owner = await _sut.RequireOwnerAsync(COMPANY, OWNER_USER);
        var manager = await _sut.RequireMemberAsync(COMPANY, MANAGER_USER);

        (await _sut.RequireManagesTeamAsync(owner, VENDAS)).TeamId.Should().Be(VENDAS);
        (await _sut.RequireManagesTeamAsync(manager, SUPORTE)).TeamId.Should().Be(SUPORTE);
    }

    [Fact]
    public async Task RequireManagesTeamAsync_ShouldThrowForbidden_WhenManagerDoesNotManageTheTeam()
    {
        var context = await _sut.RequireMemberAsync(COMPANY, MANAGER_USER);

        var act = () => _sut.RequireManagesTeamAsync(context, VENDAS);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task RequireManagesTeamAsync_ShouldThrowNotFound_WhenTeamIsDeletedOrMissing()
    {
        var context = await _sut.RequireOwnerAsync(COMPANY, OWNER_USER);
        _teams.Teams.Single(t => t.TeamId == VENDAS).Delete(OWNER_USER, NOW);

        await ((Func<Task>)(() => _sut.RequireManagesTeamAsync(context, VENDAS))).Should().ThrowAsync<NotFoundException>();
        await ((Func<Task>)(() => _sut.RequireManagesTeamAsync(context, 999))).Should().ThrowAsync<NotFoundException>();
    }

    // ---------- Troca de cargo (FR-014) ----------

    [Theory]
    [InlineData(EMPLOYEE_MEMBER)]
    [InlineData(OWNER_MEMBER)]
    [InlineData(MANAGER_MEMBER)]
    public async Task CanChangePositionAsync_ShouldAllow_WhenCallerIsTheOwner(long target)
    {
        var context = await _sut.RequireOwnerAsync(COMPANY, OWNER_USER);

        (await _sut.CanChangePositionAsync(context, target)).Should().BeTrue();
    }

    [Fact]
    public async Task CanChangePositionAsync_ShouldAllow_WhenManagerChangesCollaboratorOfManagedTeam()
    {
        var context = await _sut.RequireMemberAsync(COMPANY, MANAGER_USER);

        (await _sut.CanChangePositionAsync(context, EMPLOYEE_MEMBER)).Should().BeTrue();
    }

    [Theory]
    [InlineData(MANAGER_MEMBER)]    // ele mesmo
    [InlineData(CO_MANAGER_MEMBER)] // outro gerente da mesma equipe (também colaborador)
    [InlineData(CASHIER_MEMBER)]    // fora das equipes gerenciadas
    public async Task CanChangePositionAsync_ShouldDeny_ForbiddenTargetsOfAManager(long target)
    {
        var context = await _sut.RequireMemberAsync(COMPANY, MANAGER_USER);

        (await _sut.CanChangePositionAsync(context, target)).Should().BeFalse();
    }

    [Fact]
    public async Task CanChangePositionAsync_ShouldDeny_WhenTargetIsTheOwnerEvenAsCollaborator()
    {
        _teams.AddCollaborator(SUPORTE, OWNER_MEMBER);
        var context = await _sut.RequireMemberAsync(COMPANY, MANAGER_USER);

        (await _sut.CanChangePositionAsync(context, OWNER_MEMBER)).Should().BeFalse();
    }

    [Fact]
    public async Task CanChangePositionAsync_ShouldDeny_WhenCallerIsCommonMember()
    {
        var context = await _sut.RequireMemberAsync(COMPANY, EMPLOYEE_USER);

        (await _sut.CanChangePositionAsync(context, CASHIER_MEMBER)).Should().BeFalse();
    }
}
