using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.Domain.Validators;
using Pontua.DTO.Teams;
using Pontua.Infra.Interfaces.Repository;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Domain;

/// <summary>
/// Equipes, colaboradores e gerentes (003: US2 pelo responsável, US3 pelo gerente), com a
/// <see cref="CompanyAccessPolicy"/> real sobre equipes em memória (quickstart §2 e §3).
/// </summary>
public class TeamServiceTests
{
    /// <summary>Quarta-feira, 25/11/2026 15:00 em São Paulo (UTC−3).</summary>
    private static readonly DateTime NOW = new(2026, 11, 25, 18, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly SINCE = new(2026, 1, 1);
    private const string TIME_ZONE = "America/Sao_Paulo";

    private const long COMPANY = 3;
    private const long ANA_USER = 7;   // responsável
    private const long JOAO_USER = 8;  // gerente de Suporte e de Vendas
    private const long LIA_USER = 9;   // gerente de Vendas
    private const long CAIO_USER = 10; // colaborador de Suporte e de Vendas
    private const long DUDA_USER = 11; // colaboradora de Suporte
    private const long BETO_USER = 13; // sem equipe
    private const long RUI_USER = 14;  // inativo
    private const long ANA = 12;
    private const long JOAO = 15;
    private const long LIA = 16;
    private const long CAIO = 17;
    private const long DUDA = 18;
    private const long BETO = 19;
    private const long RUI = 20;
    private const long ATENDENTE = 41;
    private const long SUPORTE = 60;
    private const long VENDAS = 61;

    private readonly Mock<IMemberRepository<Member, MemberPosition>> _members = new();
    private readonly Mock<IScheduleRepository<Schedule>> _schedules = new();
    private readonly Mock<IInvitationRepository<Invitation>> _invitations = new();
    private readonly Mock<ICompanyRepository<Company>> _companies = new();
    private readonly Mock<IUserRepository<User>> _users = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IPlanLimitGuard> _planLimitGuard = new();
    private readonly Mock<IClock> _clock = new();

    private readonly List<Member> _memberStore = new();
    private readonly List<MemberPosition> _positionHistory = new();
    private readonly TeamStore _teams;
    private readonly HolidayStore _regions = new();
    private readonly TeamService _sut;

    public TeamServiceTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(NOW);
        var companyClock = new CompanyClock(_clock.Object);
        _teams = new TeamStore(() => _memberStore);
        _companies.Setup(r => r.GetByIdAsync(COMPANY)).ReturnsAsync(new Company
        {
            CompanyId = COMPANY, Name = "Padaria Sol", OwnerUserId = ANA_USER, TimeZone = TIME_ZONE
        });

        AddMember(ANA, ANA_USER, "Ana Silva");
        AddMember(JOAO, JOAO_USER, "João Lima");
        AddMember(LIA, LIA_USER, "Lia Rocha");
        AddMember(CAIO, CAIO_USER, "Caio Reis");
        AddMember(DUDA, DUDA_USER, "Duda Melo");
        AddMember(BETO, BETO_USER, "Beto Dias");
        AddMember(RUI, RUI_USER, "Rui Prado", MemberStatus.Inactive);

        _members.Setup(r => r.GetByIdAsync(COMPANY, It.IsAny<long>()))
            .ReturnsAsync((long _, long id) => _memberStore.FirstOrDefault(m => m.MemberId == id));
        _members.Setup(r => r.GetByCompanyAndUserAsync(COMPANY, It.IsAny<long>()))
            .ReturnsAsync((long _, long userId) => _memberStore.FirstOrDefault(m => m.UserId == userId));
        _members.Setup(r => r.ListByCompanyAsync(COMPANY)).ReturnsAsync(() => _memberStore.ToList());
        _members.Setup(r => r.ListPositionHistoryAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((IEnumerable<long> ids) => _positionHistory.Where(mp => ids.Contains(mp.MemberId)).ToList());
        _members.Setup(r => r.GetPositionIdOnAsync(It.IsAny<long>(), It.IsAny<DateOnly>()))
            .ReturnsAsync((long id, DateOnly _) => _positionHistory.FirstOrDefault(mp => mp.MemberId == id)?.PositionId);

        var users = _memberStore.ToDictionary(m => m.UserId, m => m.User!);
        _users.Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((IEnumerable<long> ids) => ids.Where(users.ContainsKey).Select(id => users[id]).ToList());
        _invitations.Setup(r => r.RevokeActiveByTeamAsync(It.IsAny<long>(), It.IsAny<DateTime>())).ReturnsAsync(2);

        // quickstart §2: Suporte (João; Caio, Duda) e Vendas (João, Lia; Caio).
        _teams.AddTeam(SUPORTE, COMPANY, "Suporte");
        _teams.AddTeam(VENDAS, COMPANY, "Vendas");
        _teams.AddManager(SUPORTE, JOAO);
        _teams.AddManager(VENDAS, JOAO);
        _teams.AddManager(VENDAS, LIA);
        _teams.AddCollaborator(SUPORTE, CAIO);
        _teams.AddCollaborator(SUPORTE, DUDA);
        _teams.AddCollaborator(VENDAS, CAIO);

        var accessPolicy = TestAccessPolicy.Create(_companies.Object, _members.Object, _teams, _schedules, companyClock);
        _sut = new TeamService(
            _teams.Object,
            _members.Object,
            _invitations.Object,
            _companies.Object,
            _users.Object,
            _unitOfWork.Object,
            accessPolicy,
            _planLimitGuard.Object,
            companyClock,
            _clock.Object,
            new TeamInsertInfoValidator(),
            new TeamUpdateInfoValidator(),
            new TeamMembersAddInfoValidator(),
            new TeamManagerAddInfoValidator(),
            NullLogger<TeamService>.Instance,
            _regions.RegionRepository);
    }

    private void AddMember(long memberId, long userId, string name, MemberStatus status = MemberStatus.Active)
    {
        _memberStore.Add(new Member
        {
            MemberId = memberId, CompanyId = COMPANY, UserId = userId, Status = status, ActiveSince = SINCE,
            User = new User { UserId = userId, Name = name }
        });
        _positionHistory.Add(new MemberPosition
        {
            MemberId = memberId, PositionId = ATENDENTE, EffectiveFrom = SINCE,
            Position = new Position { PositionId = ATENDENTE, CompanyId = COMPANY, Name = "Atendente" }
        });
    }

    private Team Team(long teamId) => _teams.Teams.Single(t => t.TeamId == teamId);

    private IEnumerable<long> CollaboratorsOf(long teamId) =>
        _teams.ActiveCollaborators.Where(l => l.TeamId == teamId).Select(l => l.MemberId);

    // ---------- Criação, renomeação e exclusão (responsável) ----------

    [Fact]
    public async Task CreateAsync_ShouldCreateTeamWithTrimmedName_WhenOwner()
    {
        var info = await _sut.CreateAsync(COMPANY, ANA_USER, new TeamInsertInfo { Name = "  Financeiro  " });

        info.Name.Should().Be("Financeiro");
        info.Collaborators.Should().Be(0);
        info.Managers.Should().BeEmpty();
        info.CreatedAt.Should().Be(NOW);
        _teams.Teams.Should().Contain(t => t.TeamId == info.TeamId && t.CreatedByUserId == ANA_USER && t.CompanyId == COMPANY);
    }

    [Theory]
    [InlineData("Suporte")]
    [InlineData("suporte")]
    [InlineData(" SUPORTE ")]
    public async Task CreateAsync_ShouldThrowConflict_WhenNameIsAlreadyUsedIgnoringCase(string name)
    {
        var act = () => _sut.CreateAsync(COMPANY, ANA_USER, new TeamInsertInfo { Name = name });

        await act.Should().ThrowAsync<ConflictException>().WithMessage(TeamService.DUPLICATE_NAME_MESSAGE);
    }

    [Fact]
    public async Task CreateAsync_ShouldThrowConflict_WhenUniqueIndexRejectsConcurrentCreation()
    {
        _teams.Mock.Setup(r => r.InsertAsync(It.IsAny<Team>()))
            .ThrowsAsync(new UniqueConstraintViolationException("ix_teams_company_name"));

        var act = () => _sut.CreateAsync(COMPANY, ANA_USER, new TeamInsertInfo { Name = "Financeiro" });

        await act.Should().ThrowAsync<ConflictException>().WithMessage(TeamService.DUPLICATE_NAME_MESSAGE);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateAsync_ShouldThrowValidation_WhenNameIsEmpty(string name)
    {
        var act = () => _sut.CreateAsync(COMPANY, ANA_USER, new TeamInsertInfo { Name = name });

        (await act.Should().ThrowAsync<ValidationException>()).Which.Errors.Should().Contain(e => e.Field == "name");
    }

    [Fact]
    public async Task CreateAsync_ShouldThrowValidation_WhenNameIsLongerThan80()
    {
        var act = () => _sut.CreateAsync(COMPANY, ANA_USER, new TeamInsertInfo { Name = new string('a', 81) });

        await act.Should().ThrowAsync<ValidationException>();
    }

    [Theory]
    [InlineData(JOAO_USER)]
    [InlineData(CAIO_USER)]
    public async Task CreateAndDelete_ShouldThrowForbidden_WhenCallerIsNotOwner(long userId)
    {
        var create = () => _sut.CreateAsync(COMPANY, userId, new TeamInsertInfo { Name = "Financeiro" });
        var delete = () => _sut.DeleteAsync(COMPANY, userId, SUPORTE);
        var rename = () => _sut.RenameAsync(COMPANY, userId, SUPORTE, new TeamUpdateInfo { Name = "Help desk" });

        await create.Should().ThrowAsync<ForbiddenException>();
        await delete.Should().ThrowAsync<ForbiddenException>();
        await rename.Should().ThrowAsync<ForbiddenException>();
        Team(SUPORTE).IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task RenameAsync_ShouldRename_AndAllowChangingOnlyTheCase()
    {
        var info = await _sut.RenameAsync(COMPANY, ANA_USER, SUPORTE, new TeamUpdateInfo { Name = "SUPORTE" });

        info.Name.Should().Be("SUPORTE");
        info.Collaborators.Should().Be(2);
        info.Managers.Select(m => m.Name).Should().Equal("João Lima");
    }

    [Fact]
    public async Task RenameAsync_ShouldThrowConflict_WhenAnotherTeamUsesTheName()
    {
        var act = () => _sut.RenameAsync(COMPANY, ANA_USER, SUPORTE, new TeamUpdateInfo { Name = "vendas" });

        await act.Should().ThrowAsync<ConflictException>();
        Team(SUPORTE).Name.Should().Be("Suporte");
    }

    [Fact]
    public async Task DeleteAsync_ShouldDeleteRemoveLinksRevokeInvitationsAndFreeTheName()
    {
        await _sut.DeleteAsync(COMPANY, ANA_USER, SUPORTE);

        Team(SUPORTE).Should().Match<Team>(t => t.DeletedAt == NOW && t.DeletedByUserId == ANA_USER);
        _teams.Collaborators.Where(l => l.TeamId == SUPORTE).Should().OnlyContain(l => l.RemovedAt == NOW && l.RemovedByUserId == ANA_USER);
        _teams.Managers.Where(l => l.TeamId == SUPORTE).Should().OnlyContain(l => !l.IsActive);
        _teams.ActiveCollaborators.Should().Contain(l => l.TeamId == VENDAS && l.MemberId == CAIO, "só os vínculos da equipe excluída");
        _invitations.Verify(r => r.RevokeActiveByTeamAsync(SUPORTE, NOW), Times.Once);
        _unitOfWork.Verify(u => u.BeginTransactionAsync(), Times.Once);
        _unitOfWork.Verify(u => u.CommitAsync(), Times.Once);

        var recreated = await _sut.CreateAsync(COMPANY, ANA_USER, new TeamInsertInfo { Name = "Suporte" });
        recreated.TeamId.Should().NotBe(SUPORTE);
    }

    [Fact]
    public async Task DeleteAsync_ShouldRollback_WhenRevokingInvitationsFails()
    {
        _invitations.Setup(r => r.RevokeActiveByTeamAsync(It.IsAny<long>(), It.IsAny<DateTime>()))
            .ThrowsAsync(new InvalidOperationException("falha"));

        var act = () => _sut.DeleteAsync(COMPANY, ANA_USER, SUPORTE);

        await act.Should().ThrowAsync<InvalidOperationException>();
        _unitOfWork.Verify(u => u.RollbackAsync(), Times.Once);
        _unitOfWork.Verify(u => u.CommitAsync(), Times.Never);
    }

    [Fact]
    public async Task DeleteAsync_ShouldThrowNotFound_WhenTeamIsAlreadyDeleted()
    {
        Team(VENDAS).Delete(ANA_USER, NOW);

        var act = () => _sut.DeleteAsync(COMPANY, ANA_USER, VENDAS);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    // ---------- Listagem e detalhe ----------

    [Fact]
    public async Task ListAsync_ShouldReturnAllTeamsByName_WhenOwner()
    {
        var teams = await _sut.ListAsync(COMPANY, ANA_USER);

        teams.Select(t => (t.Name, t.Collaborators)).Should().Equal(("Suporte", 2), ("Vendas", 1));
        teams.Single(t => t.TeamId == VENDAS).Managers.Select(m => m.Name).Should().Equal("João Lima", "Lia Rocha");
    }

    [Fact]
    public async Task ListAsync_ShouldReturnOnlyManagedTeams_WhenManager()
    {
        (await _sut.ListAsync(COMPANY, LIA_USER)).Select(t => t.TeamId).Should().Equal(VENDAS);
        (await _sut.ListAsync(COMPANY, JOAO_USER)).Select(t => t.TeamId).Should().Equal(SUPORTE, VENDAS);
    }

    [Fact]
    public async Task ListAsync_ShouldThrowForbidden_WhenCommonMember()
    {
        var act = () => _sut.ListAsync(COMPANY, CAIO_USER);

        await act.Should().ThrowAsync<ForbiddenException>().WithMessage(TeamService.LIST_FORBIDDEN_MESSAGE);
    }

    [Fact]
    public async Task GetAsync_ShouldReturnManagersAndCollaboratorsWithOtherTeams()
    {
        var detail = await _sut.GetAsync(COMPANY, JOAO_USER, SUPORTE);

        detail.Name.Should().Be("Suporte");
        detail.Managers.Select(m => m.Name).Should().Equal("João Lima");
        detail.Collaborators.Select(c => c.Name).Should().Equal("Caio Reis", "Duda Melo");
        detail.Collaborators.Single(c => c.MemberId == CAIO).OtherTeams.Should().Equal("Vendas");
        detail.Collaborators.Single(c => c.MemberId == DUDA).OtherTeams.Should().BeEmpty();
        detail.Collaborators.Should().OnlyContain(c => !c.IsManager && c.Position!.Name == "Atendente");
    }

    [Fact]
    public async Task GetAsync_ShouldThrowForbidden_WhenManagerOfAnotherTeam()
    {
        var act = () => _sut.GetAsync(COMPANY, LIA_USER, SUPORTE);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    // ---------- Colaboradores ----------

    [Fact]
    public async Task AddMembersAsync_ShouldAllowMemberInTwoTeams_AndRecordAuthorship()
    {
        await _sut.AddMembersAsync(COMPANY, ANA_USER, SUPORTE, new TeamMembersAddInfo { MemberIds = new() { BETO } });
        var detail = await _sut.AddMembersAsync(COMPANY, ANA_USER, VENDAS, new TeamMembersAddInfo { MemberIds = new() { BETO } });

        _teams.ActiveCollaborators.Where(l => l.MemberId == BETO).Select(l => l.TeamId).Should().BeEquivalentTo(new[] { SUPORTE, VENDAS });
        var beto = detail.Collaborators.Single(c => c.MemberId == BETO);
        beto.OtherTeams.Should().Equal("Suporte");
        beto.AddedAt.Should().Be(NOW);
        beto.AddedBy.Should().Be("Ana Silva");
    }

    [Fact]
    public async Task AddMembersAsync_ShouldAllowManager_InManagedTeam_IgnoringCurrentCollaborators()
    {
        var detail = await _sut.AddMembersAsync(COMPANY, LIA_USER, VENDAS, new TeamMembersAddInfo { MemberIds = new() { CAIO, DUDA, DUDA } });

        CollaboratorsOf(VENDAS).Should().BeEquivalentTo(new[] { CAIO, DUDA });
        _teams.Collaborators.Count(l => l.TeamId == VENDAS && l.MemberId == CAIO).Should().Be(1, "quem já é colaborador é ignorado");
        detail.Collaborators.Single(c => c.MemberId == DUDA).AddedBy.Should().Be("Lia Rocha");
    }

    [Fact]
    public async Task AddMembersAsync_ShouldThrowForbidden_WhenManagerOfAnotherTeam()
    {
        var act = () => _sut.AddMembersAsync(COMPANY, LIA_USER, SUPORTE, new TeamMembersAddInfo { MemberIds = new() { BETO } });

        await act.Should().ThrowAsync<ForbiddenException>();
        CollaboratorsOf(SUPORTE).Should().NotContain(BETO);
    }

    [Fact]
    public async Task AddMembersAsync_ShouldThrowForbidden_WhenCommonMember()
    {
        var act = () => _sut.AddMembersAsync(COMPANY, CAIO_USER, SUPORTE, new TeamMembersAddInfo { MemberIds = new() { BETO } });

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task AddMembersAsync_ShouldThrowBusinessRule_WhenMemberIsInactive()
    {
        var act = () => _sut.AddMembersAsync(COMPANY, JOAO_USER, SUPORTE, new TeamMembersAddInfo { MemberIds = new() { BETO, RUI } });

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage(TeamService.INACTIVE_COLLABORATOR_MESSAGE);
        CollaboratorsOf(SUPORTE).Should().NotContain(BETO, "nada é gravado");
    }

    [Fact]
    public async Task AddMembersAsync_ShouldThrowNotFound_WhenMemberDoesNotExist()
    {
        var act = () => _sut.AddMembersAsync(COMPANY, ANA_USER, SUPORTE, new TeamMembersAddInfo { MemberIds = new() { 999 } });

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task AddMembersAsync_ShouldThrowValidation_WhenListIsEmptyOrTooLong()
    {
        var empty = () => _sut.AddMembersAsync(COMPANY, ANA_USER, SUPORTE, new TeamMembersAddInfo { MemberIds = new() });
        var tooMany = () => _sut.AddMembersAsync(COMPANY, ANA_USER, SUPORTE,
            new TeamMembersAddInfo { MemberIds = Enumerable.Range(1, 51).Select(i => (long)i).ToList() });

        await empty.Should().ThrowAsync<ValidationException>();
        await tooMany.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task RemoveMemberAsync_ShouldRemoveOnlyFromThatTeam()
    {
        await _sut.RemoveMemberAsync(COMPANY, JOAO_USER, SUPORTE, CAIO);

        CollaboratorsOf(SUPORTE).Should().Equal(DUDA);
        CollaboratorsOf(VENDAS).Should().Contain(CAIO);
        _teams.Collaborators.Single(l => l.TeamId == SUPORTE && l.MemberId == CAIO).RemovedByUserId.Should().Be(JOAO_USER);
    }

    [Fact]
    public async Task RemoveMemberAsync_ShouldBeIdempotent_WhenMemberIsNotCollaborator()
    {
        var act = () => _sut.RemoveMemberAsync(COMPANY, JOAO_USER, SUPORTE, BETO);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task RemoveMemberAsync_ShouldThrowForbidden_WhenManagerOfAnotherTeam()
    {
        var act = () => _sut.RemoveMemberAsync(COMPANY, LIA_USER, SUPORTE, DUDA);

        await act.Should().ThrowAsync<ForbiddenException>();
        CollaboratorsOf(SUPORTE).Should().Contain(DUDA);
    }

    [Fact]
    public async Task ListCandidatesAsync_ShouldListActiveNonCollaboratorsWithTheirTeams()
    {
        var candidates = await _sut.ListCandidatesAsync(COMPANY, LIA_USER, VENDAS, null);

        candidates.Select(c => c.Name).Should().Equal("Ana Silva", "Beto Dias", "Duda Melo", "João Lima", "Lia Rocha");
        candidates.Single(c => c.MemberId == DUDA).Teams.Should().Equal("Suporte");
        candidates.Single(c => c.MemberId == BETO).Should().Match<MemberPick>(c => c.Position == "Atendente" && c.Teams.Count == 0);
    }

    [Fact]
    public async Task ListCandidatesAsync_ShouldFilterBySearch()
    {
        var candidates = await _sut.ListCandidatesAsync(COMPANY, ANA_USER, SUPORTE, "  li ");

        candidates.Select(c => c.MemberId).Should().Equal(JOAO, LIA);
    }

    [Fact]
    public async Task ListCandidatesAsync_ShouldThrowForbidden_WhenManagerOfAnotherTeam()
    {
        var act = () => _sut.ListCandidatesAsync(COMPANY, LIA_USER, SUPORTE, null);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    // ---------- Gerentes (só o responsável) ----------

    [Fact]
    public async Task AddManagerAsync_ShouldAssignManagerWhoIsNotCollaborator()
    {
        var detail = await _sut.AddManagerAsync(COMPANY, ANA_USER, SUPORTE, new TeamManagerAddInfo { MemberId = BETO });

        var beto = detail.Managers.Single(m => m.MemberId == BETO);
        beto.AssignedAt.Should().Be(NOW);
        beto.AssignedBy.Should().Be("Ana Silva");
        detail.Collaborators.Should().NotContain(c => c.MemberId == BETO, "gerente não precisa ser colaborador");
    }

    [Fact]
    public async Task AddManagerAsync_ShouldFlagCollaboratorAsManager()
    {
        var detail = await _sut.AddManagerAsync(COMPANY, ANA_USER, SUPORTE, new TeamManagerAddInfo { MemberId = DUDA });

        detail.Collaborators.Single(c => c.MemberId == DUDA).IsManager.Should().BeTrue();
        detail.Managers.Select(m => m.Name).Should().Equal("Duda Melo", "João Lima");
    }

    [Fact]
    public async Task AddManagerAsync_ShouldThrowConflict_WhenAlreadyManager()
    {
        var act = () => _sut.AddManagerAsync(COMPANY, ANA_USER, VENDAS, new TeamManagerAddInfo { MemberId = LIA });

        await act.Should().ThrowAsync<ConflictException>().WithMessage(TeamService.ALREADY_MANAGER_MESSAGE);
    }

    [Fact]
    public async Task AddManagerAsync_ShouldThrowBusinessRule_WhenMemberIsInactive()
    {
        var act = () => _sut.AddManagerAsync(COMPANY, ANA_USER, VENDAS, new TeamManagerAddInfo { MemberId = RUI });

        await act.Should().ThrowAsync<BusinessRuleException>();
    }

    [Fact]
    public async Task ManagerOperations_ShouldThrowForbidden_WhenCallerIsAManager()
    {
        var add = () => _sut.AddManagerAsync(COMPANY, JOAO_USER, SUPORTE, new TeamManagerAddInfo { MemberId = DUDA });
        var remove = () => _sut.RemoveManagerAsync(COMPANY, JOAO_USER, VENDAS, LIA);

        await add.Should().ThrowAsync<ForbiddenException>();
        await remove.Should().ThrowAsync<ForbiddenException>();
        _teams.ActiveManagers.Should().Contain(l => l.TeamId == VENDAS && l.MemberId == LIA);
    }

    [Fact]
    public async Task RemoveManagerAsync_ShouldEndManagementAndAccess()
    {
        await _sut.RemoveManagerAsync(COMPANY, ANA_USER, VENDAS, LIA);

        _teams.Managers.Single(l => l.TeamId == VENDAS && l.MemberId == LIA).Should().Match<TeamManager>(l =>
            l.RemovedAt == NOW && l.RemovedByUserId == ANA_USER);
        var act = () => _sut.ListAsync(COMPANY, LIA_USER);
        await act.Should().ThrowAsync<ForbiddenException>("deixou de gerenciar equipes");
    }

    // ---------- Limites do plano (004) ----------

    [Fact]
    public async Task CreateAsync_ShouldCheckThePlanInsideATransaction()
    {
        await _sut.CreateAsync(COMPANY, ANA_USER, new TeamInsertInfo { Name = "Financeiro" });

        _planLimitGuard.Verify(g => g.EnsureCanAddTeamAsync(COMPANY), Times.Once);
        _unitOfWork.Verify(u => u.BeginTransactionAsync(), Times.Once);
        _unitOfWork.Verify(u => u.CommitAsync(), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_ShouldNotCreateAndRollback_WhenPlanLimitIsReached()
    {
        _planLimitGuard.Setup(g => g.EnsureCanAddTeamAsync(COMPANY))
            .ThrowsAsync(new PlanLimitException(PlanLimitException.PLAN_LIMIT_TEAMS, PlanLimitGuard.TEAMS_NOT_ALLOWED_MESSAGE));
        var before = _teams.Teams.Count;

        var act = () => _sut.CreateAsync(COMPANY, ANA_USER, new TeamInsertInfo { Name = "Financeiro" });

        (await act.Should().ThrowAsync<PlanLimitException>()).Which.Code.Should().Be("plan_limit_teams");
        _teams.Teams.Should().HaveCount(before);
        _unitOfWork.Verify(u => u.RollbackAsync(), Times.Once);
        _unitOfWork.Verify(u => u.CommitAsync(), Times.Never);
    }

    [Fact]
    public async Task ActionsThatDoNotIncreaseUsage_ShouldNotCheckThePlan()
    {
        // FR-011: acima do limite, incluir quem já é membro, remover, gerentes e excluir equipe continuam valendo.
        _planLimitGuard.Setup(g => g.EnsureCanAddTeamAsync(It.IsAny<long>()))
            .ThrowsAsync(new PlanLimitException(PlanLimitException.PLAN_LIMIT_TEAMS, PlanLimitGuard.TEAMS_NOT_ALLOWED_MESSAGE));
        _planLimitGuard.Setup(g => g.EnsureCanAddMembersAsync(It.IsAny<long>(), It.IsAny<int>()))
            .ThrowsAsync(new PlanLimitException(PlanLimitException.PLAN_LIMIT_MEMBERS, "Seu plano permite até 10 colaboradores."));

        await _sut.AddMembersAsync(COMPANY, ANA_USER, SUPORTE, new TeamMembersAddInfo { MemberIds = new() { BETO } });
        await _sut.RemoveMemberAsync(COMPANY, ANA_USER, SUPORTE, BETO);
        await _sut.DeleteAsync(COMPANY, ANA_USER, VENDAS);

        _planLimitGuard.VerifyNoOtherCalls();
    }
}
