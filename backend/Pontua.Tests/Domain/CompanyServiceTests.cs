using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.Domain.Validators;
using Pontua.DTO.Companies;
using Pontua.DTO.Plans;
using Pontua.Infra.Interfaces.Repository;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Domain;

public class CompanyServiceTests
{
    // 15:00 UTC = 12:00 em São Paulo; 01:00 UTC do dia seguinte ainda é 25/11 em São Paulo.
    private static readonly DateTime NOW = new(2026, 11, 25, 15, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly TODAY = new(2026, 11, 25);

    private const long ANA = 7;
    private const long JOAO = 8;

    private readonly Mock<ICompanyRepository<Company>> _companies = new();
    private readonly Mock<IMemberRepository<Member, MemberPosition>> _members = new();
    private readonly Mock<IPositionRepository<Position>> _positions = new();
    private readonly Mock<IScheduleRepository<Schedule>> _schedules = new();
    private readonly Mock<IUserRepository<User>> _users = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<ISubscriptionService> _subscriptions = new();
    private readonly Mock<IClock> _clock = new();

    private readonly List<Company> _companyStore = new();
    private readonly List<Member> _memberStore = new();
    private readonly List<Position> _positionStore = new();
    private readonly List<Schedule> _scheduleStore = new();
    private readonly List<MemberPosition> _memberPositionStore = new();
    private readonly TeamStore _teams = new();

    private readonly Dictionary<long, User> _userStore;
    private readonly CompanyService _sut;

    public CompanyServiceTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(NOW);
        var companyClock = new CompanyClock(_clock.Object);

        var users = _userStore = new Dictionary<long, User>
        {
            [ANA] = new() { UserId = ANA, Name = "Ana Silva", Email = "ana@ex.com" },
            [JOAO] = new() { UserId = JOAO, Name = "João Lima", Email = "joao@ex.com" }
        };
        _users.Setup(r => r.GetByIdAsync(It.IsAny<long>())).ReturnsAsync((long id) => users.GetValueOrDefault(id));

        _companies.Setup(r => r.InsertAsync(It.IsAny<Company>())).ReturnsAsync((Company c) =>
        {
            c.CompanyId = 100 + _companyStore.Count;
            _companyStore.Add(c);
            return c;
        });
        _companies.Setup(r => r.GetByIdAsync(It.IsAny<long>()))
            .ReturnsAsync((long id) => _companyStore.FirstOrDefault(c => c.CompanyId == id));
        _companies.Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((IEnumerable<long> ids) => _companyStore.Where(c => ids.Contains(c.CompanyId)).ToList());
        _companies.Setup(r => r.UpdateAsync(It.IsAny<Company>())).ReturnsAsync((Company c) => c);

        _members.Setup(r => r.InsertAsync(It.IsAny<Member>())).ReturnsAsync((Member m) =>
        {
            m.MemberId = 200 + _memberStore.Count;
            m.User = users[m.UserId];
            _memberStore.Add(m);
            return m;
        });
        _members.Setup(r => r.GetByCompanyAndUserAsync(It.IsAny<long>(), It.IsAny<long>()))
            .ReturnsAsync((long companyId, long userId) =>
                _memberStore.FirstOrDefault(m => m.CompanyId == companyId && m.UserId == userId));
        _members.Setup(r => r.ListByUserAsync(It.IsAny<long>()))
            .ReturnsAsync((long userId) => _memberStore.Where(m => m.UserId == userId).ToList());
        _members.Setup(r => r.GetByIdAsync(It.IsAny<long>(), It.IsAny<long>()))
            .ReturnsAsync((long companyId, long memberId) =>
                _memberStore.FirstOrDefault(m => m.CompanyId == companyId && m.MemberId == memberId));
        _members.Setup(r => r.GetPositionIdOnAsync(It.IsAny<long>(), It.IsAny<DateOnly>()))
            .ReturnsAsync((long id, DateOnly date) => _memberPositionStore
                .Where(mp => mp.MemberId == id && mp.EffectiveFrom <= date).MaxBy(mp => mp.EffectiveFrom)?.PositionId);
        _members.Setup(r => r.UpsertPositionAsync(It.IsAny<MemberPosition>())).ReturnsAsync((MemberPosition mp) =>
        {
            mp.MemberPositionId = 400 + _memberPositionStore.Count;
            mp.Position = _positionStore.First(p => p.PositionId == mp.PositionId);
            _memberPositionStore.Add(mp);
            return mp;
        });
        _members.Setup(r => r.ListPositionHistoryAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((IEnumerable<long> ids) => _memberPositionStore.Where(mp => ids.Contains(mp.MemberId)).ToList());

        _positions.Setup(r => r.InsertAsync(It.IsAny<Position>())).ReturnsAsync((Position p) =>
        {
            p.PositionId = 300 + _positionStore.Count;
            _positionStore.Add(p);
            return p;
        });
        _schedules.Setup(r => r.InsertAsync(It.IsAny<Schedule>())).ReturnsAsync((Schedule s) =>
        {
            s.ScheduleId = 500 + _scheduleStore.Count;
            _scheduleStore.Add(s);
            return s;
        });

        // Política real sobre os mesmos repositórios: o isolamento entre empresas é testado de ponta a ponta.
        var accessPolicy = TestAccessPolicy.Create(
            _companies.Object, _members.Object, _teams, _schedules, companyClock, () => _scheduleStore);

        _sut = new CompanyService(
            _companies.Object,
            _members.Object,
            _positions.Object,
            _teams.Object,
            _schedules.Object,
            _users.Object,
            _unitOfWork.Object,
            accessPolicy,
            _subscriptions.Object,
            companyClock,
            _clock.Object,
            new CompanyInsertInfoValidator(),
            new CompanyUpdateInfoValidator(),
            new TransferOwnershipInfoValidator(),
            NullLogger<CompanyService>.Instance);
    }

    [Fact]
    public async Task CreateAsync_ShouldMakeCreatorOwnerAndActiveMember_WhenDataIsValid()
    {
        var info = await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = " Padaria Sol ", Document = "12345678000190" });

        var company = _companyStore.Single();
        company.Name.Should().Be("Padaria Sol");
        company.OwnerUserId.Should().Be(ANA);
        company.TimeZone.Should().Be(Company.DEFAULT_TIME_ZONE);
        company.ManualRetroDays.Should().Be(Company.DEFAULT_MANUAL_RETRO_DAYS);

        var member = _memberStore.Single();
        member.CompanyId.Should().Be(company.CompanyId);
        member.UserId.Should().Be(ANA);
        member.Status.Should().Be(MemberStatus.Active);
        member.ActiveSince.Should().Be(TODAY);

        info.Owner.UserId.Should().Be(ANA);
        info.Owner.MemberId.Should().Be(member.MemberId);
        info.Owner.Name.Should().Be("Ana Silva");
        info.MyAccess.IsOwner.Should().BeTrue();
        info.MyAccess.MemberId.Should().Be(member.MemberId);

        _unitOfWork.Verify(u => u.BeginTransactionAsync(), Times.Once);
        _unitOfWork.Verify(u => u.CommitAsync(), Times.Once);
        _unitOfWork.Verify(u => u.RollbackAsync(), Times.Never);
    }

    // ---------- 007 (R-08): empresa criada no assistente de cadastro ----------

    [Fact]
    public async Task CreateAsync_ShouldRecordOnboardingCompany_WhenUserIsInTheSignupWizard()
    {
        _userStore[ANA].OnboardingCompletedAt = null; // assistente em andamento

        var info = await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Padaria Sol" });
        await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Outra Padaria" });

        _userStore[ANA].OnboardingCompanyId.Should().Be(info.CompanyId, "só a primeira empresa do assistente é registrada");
        _users.Verify(r => r.UpdateAsync(It.Is<User>(u => u.UserId == ANA)), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_ShouldNotTouchOnboarding_WhenWizardIsAlreadyCompleted()
    {
        _userStore[ANA].OnboardingCompletedAt = NOW.AddDays(-30); // conta anterior à 007 ou assistente concluído

        await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Padaria Sol" });

        _userStore[ANA].OnboardingCompanyId.Should().BeNull();
        _users.Verify(r => r.UpdateAsync(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_ShouldCreateResponsavelPositionWithDefaultWeeklySchedule_WhenCompanyIsCreated()
    {
        await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Padaria Sol" });

        var position = _positionStore.Single();
        position.Name.Should().Be(CompanyService.OWNER_POSITION_NAME);

        var schedule = _scheduleStore.Single();
        schedule.PositionId.Should().Be(position.PositionId);
        schedule.MemberId.Should().BeNull();
        schedule.Mode.Should().Be(ScheduleMode.Weekly);
        schedule.EffectiveFrom.Should().Be(TODAY);
        schedule.WeeklyMinutes.Should().Be(2400);
        schedule.Days.Select(d => d.DayOfWeek).Should().Equal(
            DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday);
        schedule.Days.Should().OnlyContain(d => d.DailyMinutes == 480);
        schedule.Periods.Select(p => (p.Sequence, p.Name, p.ExpectedTime, p.DayOfWeek)).Should().Equal(
            (1, "Entrada", new TimeOnly(8, 0), (DayOfWeek?)null),
            (2, "Pausa", new TimeOnly(12, 0), (DayOfWeek?)null),
            (3, "Retorno", new TimeOnly(13, 0), (DayOfWeek?)null),
            (4, "Saída", new TimeOnly(17, 0), (DayOfWeek?)null));

        var memberPosition = _memberPositionStore.Single();
        memberPosition.MemberId.Should().Be(_memberStore.Single().MemberId);
        memberPosition.PositionId.Should().Be(position.PositionId);
        memberPosition.EffectiveFrom.Should().Be(TODAY);
    }

    [Fact]
    public async Task CreateAsync_ShouldUseCompanyTimeZoneForActiveSince_WhenUtcDateDiffersFromLocalDate()
    {
        // 01:30 UTC de 26/11 = 22:30 de 25/11 em São Paulo.
        _clock.Setup(c => c.UtcNow).Returns(new DateTime(2026, 11, 26, 1, 30, 0, DateTimeKind.Utc));

        await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Padaria Sol", TimeZone = "America/Sao_Paulo" });

        _memberStore.Single().ActiveSince.Should().Be(TODAY);
        _scheduleStore.Single().EffectiveFrom.Should().Be(TODAY);
    }

    [Theory]
    [InlineData("", "name", null, null)]
    [InlineData("Padaria", "timeZone", "Lua/Crescente", null)]
    [InlineData("Padaria", "document", null, "12.345.678/0001-90")]
    public async Task CreateAsync_ShouldThrowValidation_WhenInputIsInvalid(string name, string field, string? timeZone, string? document)
    {
        var act = () => _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = name, TimeZone = timeZone, Document = document });

        var ex = await act.Should().ThrowAsync<ValidationException>();
        ex.Which.Errors.Should().Contain(e => e.Field == field);
        _unitOfWork.Verify(u => u.BeginTransactionAsync(), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_ShouldRollback_WhenAnyInsertFails()
    {
        _positions.Setup(r => r.InsertAsync(It.IsAny<Position>())).ThrowsAsync(new InvalidOperationException("falha"));

        var act = () => _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Padaria Sol" });

        await act.Should().ThrowAsync<InvalidOperationException>();
        _unitOfWork.Verify(u => u.RollbackAsync(), Times.Once);
        _unitOfWork.Verify(u => u.CommitAsync(), Times.Never);
    }

    [Fact]
    public async Task ListAsync_ShouldReturnBothCompaniesAsOwnerWithResponsavelPosition_WhenUserCreatedTwoCompanies()
    {
        await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Padaria Sol" });
        await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Café Lua" });

        var list = await _sut.ListAsync(ANA);

        list.Select(c => c.Name).Should().Equal("Café Lua", "Padaria Sol");
        list.Should().OnlyContain(c => c.IsOwner && !c.ManagesTeams && c.PositionName == CompanyService.OWNER_POSITION_NAME);
        list.Select(c => c.CompanyId).Should().OnlyHaveUniqueItems();
        list.Select(c => c.MemberId).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task ListAsync_ShouldIgnoreInactiveMemberships_WhenUserWasDeactivated()
    {
        var created = await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Padaria Sol" });
        _memberStore.Add(new Member
        {
            MemberId = 999, CompanyId = created.CompanyId, UserId = JOAO, Status = MemberStatus.Inactive, ActiveSince = TODAY
        });

        var list = await _sut.ListAsync(JOAO);

        list.Should().BeEmpty();
    }

    [Fact]
    public async Task GetAsync_ShouldThrowNotFound_WhenUserHasNoLinkWithCompany()
    {
        var created = await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Padaria Sol" });

        var act = () => _sut.GetAsync(created.CompanyId, JOAO);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task GetAsync_ShouldReturnOnlyRequestedCompany_WhenOwnerHasTwoCompanies()
    {
        var first = await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Padaria Sol" });
        var second = await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Café Lua" });

        var info = await _sut.GetAsync(second.CompanyId, ANA);

        info.CompanyId.Should().Be(second.CompanyId);
        info.Name.Should().Be("Café Lua");
        info.MyAccess.MemberId.Should().NotBe(first.MyAccess.MemberId);
    }

    // ---------- Equipes no myAccess e na lista (003) ----------

    private async Task<(CompanyInfo Company, Member Joao)> CompanyWithJoaoAsync()
    {
        var created = await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Padaria Sol" });
        var joao = new Member
        {
            MemberId = 999, CompanyId = created.CompanyId, UserId = JOAO, Status = MemberStatus.Active, ActiveSince = TODAY
        };
        _memberStore.Add(joao);
        return (created, joao);
    }

    [Fact]
    public async Task GetAsync_ShouldReturnManagedTeamsSortedAndTeamIds_WhenMemberManagesTeams()
    {
        var (created, joao) = await CompanyWithJoaoAsync();
        _teams.AddTeam(61, created.CompanyId, "Vendas");
        _teams.AddTeam(60, created.CompanyId, "Suporte");
        _teams.AddTeam(62, created.CompanyId, "Caixa");
        _teams.AddManager(61, joao.MemberId);
        _teams.AddManager(60, joao.MemberId);
        _teams.AddCollaborator(62, joao.MemberId);

        var info = await _sut.GetAsync(created.CompanyId, JOAO);

        info.MyAccess.IsOwner.Should().BeFalse();
        info.MyAccess.ManagedTeams.Select(t => (t.TeamId, t.Name)).Should().Equal((60L, "Suporte"), (61L, "Vendas"));
        info.MyAccess.TeamIds.Should().Equal(62);
        info.MyAccess.RecordsPunchesToday.Should().BeTrue();
        info.MyAccess.TeamsMigrationNotice.Should().BeFalse();
    }

    [Fact]
    public async Task GetAsync_ShouldReportRecordsPunchesTodayFalse_WhenOwnerPositionStopsRecordingPunches()
    {
        var created = await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Padaria Sol" });
        var positionId = _positionStore.Single().PositionId;
        _scheduleStore.Clear(); // mesma vigência substitui a versão (R-08)
        _scheduleStore.Add(ScheduleFactory.NoPunch(created.CompanyId, positionId, TODAY, ANA, NOW));

        var info = await _sut.GetAsync(created.CompanyId, ANA);

        info.MyAccess.RecordsPunchesToday.Should().BeFalse();
    }

    [Fact]
    public async Task GetAsync_ShouldShowMigrationNoticeOnlyToTheOwner()
    {
        var (created, _) = await CompanyWithJoaoAsync();
        _companyStore.Single().TeamsMigrationNotice = true;

        (await _sut.GetAsync(created.CompanyId, ANA)).MyAccess.TeamsMigrationNotice.Should().BeTrue();
        (await _sut.GetAsync(created.CompanyId, JOAO)).MyAccess.TeamsMigrationNotice.Should().BeFalse();
    }

    [Fact]
    public async Task DismissTeamsMigrationNoticeAsync_ShouldClearNotice_WhenOwner()
    {
        var created = await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Padaria Sol" });
        _companyStore.Single().TeamsMigrationNotice = true;

        await _sut.DismissTeamsMigrationNoticeAsync(created.CompanyId, ANA);

        _companyStore.Single().TeamsMigrationNotice.Should().BeFalse();
        (await _sut.GetAsync(created.CompanyId, ANA)).MyAccess.TeamsMigrationNotice.Should().BeFalse();
    }

    [Fact]
    public async Task DismissTeamsMigrationNoticeAsync_ShouldThrowForbidden_WhenNotOwner()
    {
        var (created, _) = await CompanyWithJoaoAsync();
        _companyStore.Single().TeamsMigrationNotice = true;

        var act = () => _sut.DismissTeamsMigrationNoticeAsync(created.CompanyId, JOAO);

        await act.Should().ThrowAsync<ForbiddenException>();
        _companyStore.Single().TeamsMigrationNotice.Should().BeTrue();
    }

    [Fact]
    public async Task ListAsync_ShouldReportManagesTeams_OnlyForActiveManagement()
    {
        var (created, joao) = await CompanyWithJoaoAsync();
        _teams.AddTeam(60, created.CompanyId, "Suporte");
        var link = _teams.AddManager(60, joao.MemberId);

        (await _sut.ListAsync(JOAO)).Single().ManagesTeams.Should().BeTrue();

        link.Remove(ANA, NOW);
        (await _sut.ListAsync(JOAO)).Single().ManagesTeams.Should().BeFalse();
    }

    [Fact]
    public async Task UpdateAsync_ShouldThrowForbidden_WhenUserIsMemberButNotOwner()
    {
        var created = await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Padaria Sol" });
        _memberStore.Add(new Member
        {
            MemberId = 999, CompanyId = created.CompanyId, UserId = JOAO, Status = MemberStatus.Active, ActiveSince = TODAY
        });

        var act = () => _sut.UpdateAsync(created.CompanyId, JOAO,
            new CompanyUpdateInfo { Name = "Outra", TimeZone = "America/Sao_Paulo", ManualRetroDays = 30 });

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task UpdateAsync_ShouldPersistChanges_WhenUserIsOwner()
    {
        var created = await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Padaria Sol" });

        var info = await _sut.UpdateAsync(created.CompanyId, ANA, new CompanyUpdateInfo
        {
            Name = "Padaria Sol Nascente",
            Document = "",
            TimeZone = "America/Manaus",
            ManualRetroDays = 10
        });

        info.Name.Should().Be("Padaria Sol Nascente");
        info.Document.Should().BeNull();
        info.TimeZone.Should().Be("America/Manaus");
        info.ManualRetroDays.Should().Be(10);
        _companies.Verify(r => r.UpdateAsync(It.IsAny<Company>()), Times.Once);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(366)]
    public async Task UpdateAsync_ShouldThrowValidation_WhenManualRetroDaysIsOutOfRange(int days)
    {
        var created = await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Padaria Sol" });

        var act = () => _sut.UpdateAsync(created.CompanyId, ANA,
            new CompanyUpdateInfo { Name = "Padaria Sol", TimeZone = "America/Sao_Paulo", ManualRetroDays = days });

        var ex = await act.Should().ThrowAsync<ValidationException>();
        ex.Which.Errors.Should().Contain(e => e.Field == "manualRetroDays");
    }

    // ---------- Plano (004) ----------

    [Fact]
    public async Task CreateAsync_ShouldCreateFreeSubscriptionInsideTheCompanyTransaction()
    {
        var inTransaction = false;
        var createdInsideTransaction = false;
        _unitOfWork.Setup(u => u.BeginTransactionAsync()).Callback(() => inTransaction = true).Returns(Task.CompletedTask);
        _unitOfWork.Setup(u => u.CommitAsync()).Callback(() => inTransaction = false).Returns(Task.CompletedTask);
        _subscriptions.Setup(s => s.CreateFreeAsync(It.IsAny<long>(), It.IsAny<DateTime>(), It.IsAny<long?>()))
            .Callback(() => createdInsideTransaction = inTransaction)
            .ReturnsAsync(new CompanySubscription { Plan = PlanCode.Free });
        _subscriptions.Setup(s => s.GetSummaryAsync(It.IsAny<long>(), It.IsAny<bool>()))
            .ReturnsAsync(new CompanyPlanSummary { Code = "free", Name = "Grátis" });

        var info = await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Padaria Lua" });

        createdInsideTransaction.Should().BeTrue();
        _subscriptions.Verify(s => s.CreateFreeAsync(info.CompanyId, NOW, ANA), Times.Once);
        info.Plan!.Code.Should().Be("free");
    }

    [Fact]
    public async Task GetAsync_ShouldIncludeThePlanSummary_ForEveryMember()
    {
        var summary = new CompanyPlanSummary
        {
            Code = "free", Name = "Grátis",
            Limits = new PlanLimitsInfo { MaxTeams = 0, MaxMembers = 10 },
            Usage = new PlanUsageInfo { Members = 15, ReservedSeats = 0, Teams = 2 },
            OverLimit = true
        };
        var created = await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Padaria Sol" });
        _subscriptions.Setup(s => s.GetSummaryAsync(created.CompanyId, It.IsAny<bool>())).ReturnsAsync(summary);

        var info = await _sut.GetAsync(created.CompanyId, ANA);

        info.Plan.Should().BeSameAs(summary);
        info.Plan!.OverLimit.Should().BeTrue();
    }

    [Fact]
    public async Task GetAsync_ShouldExposePositionsInPlanLimitsAndUsage()
    {
        // Adendo de cargos: CompanyInfo.plan.limits.maxPositions e plan.usage.positions.
        var created = await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Padaria Sol" });
        _subscriptions.Setup(s => s.GetSummaryAsync(created.CompanyId, It.IsAny<bool>())).ReturnsAsync(new CompanyPlanSummary
        {
            Code = "free", Name = "Grátis",
            Limits = new PlanLimitsInfo { MaxTeams = 0, MaxMembers = 10, MaxPositions = 3 },
            Usage = new PlanUsageInfo { Members = 2, ReservedSeats = 0, Teams = 0, Positions = 1 }
        });

        var info = await _sut.GetAsync(created.CompanyId, ANA);

        var json = JsonSerializer.Serialize(info);
        json.Should().Contain("\"maxPositions\":3").And.Contain("\"positions\":1");
    }

    [Fact]
    public async Task GetAsync_ShouldExposeThePlanBillingPeriod_AlwaysSerialized()
    {
        var created = await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Padaria Sol" });
        _subscriptions.Setup(s => s.GetSummaryAsync(created.CompanyId, It.IsAny<bool>()))
            .ReturnsAsync(new CompanyPlanSummary { Code = "team", Name = "Equipe", BillingPeriod = "yearly" });

        var info = await _sut.GetAsync(created.CompanyId, ANA);

        info.Plan!.BillingPeriod.Should().Be("yearly");
        JsonSerializer.Serialize(info).Should().Contain("\"billingPeriod\":\"yearly\"");
        JsonSerializer.Serialize(new CompanyPlanSummary { Code = "free", Name = "Grátis" })
            .Should().Contain("\"billingPeriod\":null");
    }

    // ---------- pendingPayment só para o responsável (006, T004) ----------

    [Fact]
    public async Task GetAsync_ShouldAskForThePendingPayment_OnlyWhenTheCallerIsTheOwner()
    {
        var (created, _) = await CompanyWithJoaoAsync();
        _subscriptions.Invocations.Clear();

        await _sut.GetAsync(created.CompanyId, ANA);
        await _sut.GetAsync(created.CompanyId, JOAO);

        _subscriptions.Verify(s => s.GetSummaryAsync(created.CompanyId, true), Times.Once);
        _subscriptions.Verify(s => s.GetSummaryAsync(created.CompanyId, false), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_ShouldBuildThePlanSummaryAsTheOwner()
    {
        var created = await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Padaria Sol" });

        _subscriptions.Verify(s => s.GetSummaryAsync(created.CompanyId, true), Times.Once);
    }

    [Fact]
    public async Task ListAsync_ShouldNotBuildPlanSummariesPerCompany_WhenUserHasSeveralCompanies()
    {
        // A lista (CompanySummary) não traz o plano: nenhuma consulta de resumo/cobrança por empresa (sem N+1).
        await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Padaria Sol" });
        await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Café Lua" });
        await _sut.CreateAsync(ANA, new CompanyInsertInfo { Name = "Mercado Sol" });
        _subscriptions.Invocations.Clear();
        _companies.Invocations.Clear();

        var list = await _sut.ListAsync(ANA);

        list.Should().HaveCount(3);
        _subscriptions.Verify(s => s.GetSummaryAsync(It.IsAny<long>(), It.IsAny<bool>()), Times.Never);
        _companies.Verify(r => r.GetByIdsAsync(It.IsAny<IEnumerable<long>>()), Times.Once);
        _companies.Verify(r => r.GetByIdAsync(It.IsAny<long>()), Times.Never);
        JsonSerializer.Serialize(list).Should().NotContain("pendingPayment");
    }
}
