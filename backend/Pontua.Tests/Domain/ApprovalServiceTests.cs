using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.Domain.Validators;
using Pontua.DTO.Approvals;
using Pontua.DTO.Punches;
using Pontua.Infra.Interfaces.Repository;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Domain;

/// <summary>
/// Painel de pendências e aprovação/rejeição (US6: FR-023 a FR-025, R-11, R-12; escopo por equipe e cargo sem ponto
/// da 003), com a <see cref="CompanyAccessPolicy"/> real sobre repositórios em memória.
/// </summary>
public class ApprovalServiceTests
{
    /// <summary>Quarta-feira, 25/11/2026 15:00 em São Paulo (UTC−3).</summary>
    private static readonly DateTime NOW = new(2026, 11, 25, 18, 0, 0, DateTimeKind.Utc);

    private static readonly DateOnly MON = new(2026, 11, 23);
    private static readonly DateOnly TUE = MON.AddDays(1);
    private static readonly DateOnly WED = MON.AddDays(2);
    private const string TIME_ZONE = "America/Sao_Paulo";

    private const long COMPANY = 3;
    private const long ANA_USER = 7;   // responsável
    private const long JOAO_USER = 8;  // gerente da equipe Atendimento (e colaborador dela)
    private const long MARIA_USER = 9; // atendente
    private const long PEDRO_USER = 10; // caixa
    private const long ANA = 12;
    private const long JOAO = 15;
    private const long MARIA = 16;
    private const long PEDRO = 17;
    private const long RESPONSAVEL = 40;
    private const long ATENDENTE = 41;
    private const long CAIXA = 42;
    private const long ATENDIMENTO_TEAM = 60;
    private const long CAIXA_TEAM = 61;

    private readonly Mock<IPunchRepository<Punch, PunchStatusChange>> _punches = new();
    private readonly Mock<IMemberRepository<Member, MemberPosition>> _members = new();
    private readonly Mock<IScheduleRepository<Schedule>> _schedules = new();
    private readonly Mock<ICompanyRepository<Company>> _companies = new();
    private readonly Mock<IUserRepository<User>> _users = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IClock> _clock = new();

    private readonly List<Member> _memberStore = new();
    private readonly List<MemberPosition> _positionHistory = new();
    private readonly List<Schedule> _scheduleStore = new();
    private readonly TeamStore _teams = new();
    private readonly List<Punch> _store = new();
    private readonly List<PunchStatusChange> _changes = new();
    private readonly CompanyClock _companyClock;
    private long _lastNsr;

    private readonly JustificationStore _justifications = new();
    private readonly ApprovalService _sut;

    public ApprovalServiceTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(NOW);
        _companyClock = new CompanyClock(_clock.Object);
        _companies.Setup(r => r.GetByIdAsync(COMPANY)).ReturnsAsync(new Company
        {
            CompanyId = COMPANY, Name = "Padaria Sol", OwnerUserId = ANA_USER, TimeZone = TIME_ZONE, ManualRetroDays = 30
        });

        var positions = new Dictionary<long, Position>
        {
            [RESPONSAVEL] = new() { PositionId = RESPONSAVEL, CompanyId = COMPANY, Name = "Responsável" },
            [ATENDENTE] = new() { PositionId = ATENDENTE, CompanyId = COMPANY, Name = "Atendente" },
            [CAIXA] = new() { PositionId = CAIXA, CompanyId = COMPANY, Name = "Caixa" }
        };
        AddMember(ANA, ANA_USER, "Ana Silva", RESPONSAVEL, positions);
        AddMember(JOAO, JOAO_USER, "João Lima", ATENDENTE, positions);
        AddMember(MARIA, MARIA_USER, "Maria Souza", ATENDENTE, positions);
        AddMember(PEDRO, PEDRO_USER, "Pedro Alves", CAIXA, positions);

        _members.Setup(r => r.GetByIdAsync(COMPANY, It.IsAny<long>()))
            .ReturnsAsync((long _, long id) => _memberStore.FirstOrDefault(m => m.MemberId == id));
        _members.Setup(r => r.GetByCompanyAndUserAsync(COMPANY, It.IsAny<long>()))
            .ReturnsAsync((long _, long userId) => _memberStore.FirstOrDefault(m => m.UserId == userId));
        _members.Setup(r => r.ListByCompanyAsync(COMPANY)).ReturnsAsync(() => _memberStore.ToList());
        // Atendimento: gerente João (também colaborador) e Maria; Caixa: Pedro, sem gerente.
        _teams.AddTeam(ATENDIMENTO_TEAM, COMPANY, "Atendimento");
        _teams.AddTeam(CAIXA_TEAM, COMPANY, "Caixa");
        _teams.AddManager(ATENDIMENTO_TEAM, JOAO);
        _teams.AddCollaborator(ATENDIMENTO_TEAM, JOAO);
        _teams.AddCollaborator(ATENDIMENTO_TEAM, MARIA);
        _teams.AddCollaborator(CAIXA_TEAM, PEDRO);
        _members.Setup(r => r.ListPositionHistoryAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((IEnumerable<long> ids) => _positionHistory.Where(mp => ids.Contains(mp.MemberId)).ToList());
        _members.Setup(r => r.GetPositionIdOnAsync(It.IsAny<long>(), It.IsAny<DateOnly>()))
            .ReturnsAsync((long id, DateOnly date) => _positionHistory
                .Where(mp => mp.MemberId == id && mp.EffectiveFrom <= date)
                .MaxBy(mp => mp.EffectiveFrom)?.PositionId);

        // Jornada padrão (seg–sex, 4 períodos, 480 min) para os três cargos.
        _scheduleStore.AddRange(positions.Keys.Select((id, i) =>
        {
            var schedule = ScheduleFactory.Create(ScheduleFactory.DefaultWeekly(), COMPANY, id, null, new DateOnly(2026, 1, 1), ANA_USER, NOW);
            schedule.ScheduleId = 90 + i;
            return schedule;
        }));
        _schedules.Setup(r => r.ListByMembersAsync(It.IsAny<IEnumerable<long>>())).ReturnsAsync(new List<Schedule>());
        _schedules.Setup(r => r.ListByPositionsAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((IEnumerable<long> ids) => _scheduleStore.Where(s => ids.Contains(s.PositionId!.Value)).ToList());

        _punches.Setup(r => r.GetByIdAsync(COMPANY, It.IsAny<long>()))
            .ReturnsAsync((long _, long id) => _store.FirstOrDefault(p => p.PunchId == id));
        _punches.Setup(r => r.ListByCompanyAsync(COMPANY, It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<IEnumerable<long>?>()))
            .ReturnsAsync((long _, DateOnly start, DateOnly end, IEnumerable<long>? ids) => _store
                .Where(p => p.WorkDate >= start && p.WorkDate <= end && (ids == null || ids.Contains(p.MemberId)))
                .OrderBy(p => p.PunchedAt).ToList());
        _punches.Setup(r => r.ListByMemberAsync(It.IsAny<long>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>()))
            .ReturnsAsync((long id, DateOnly start, DateOnly end) => _store
                .Where(p => p.MemberId == id && p.WorkDate >= start && p.WorkDate <= end).OrderBy(p => p.PunchedAt).ToList());
        _punches.Setup(r => r.UpdateStatusAsync(It.IsAny<Punch>(), It.IsAny<PunchStatusChange>()))
            .ReturnsAsync((Punch p, PunchStatusChange change) =>
            {
                change.PunchId = p.PunchId;
                _changes.Add(change);
                return true;
            });
        _punches.Setup(r => r.ListStatusHistoriesAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((IEnumerable<long> ids) => _changes.Where(c => ids.Contains(c.PunchId)).ToList());

        var names = _memberStore.ToDictionary(m => m.UserId, m => m.User!);
        _users.Setup(r => r.GetByIdAsync(It.IsAny<long>())).ReturnsAsync((long id) => names.GetValueOrDefault(id));
        _users.Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((IEnumerable<long> ids) => ids.Where(names.ContainsKey).Select(id => names[id]).ToList());

        _sut = new ApprovalService(
            _punches.Object,
            _members.Object,
            _schedules.Object,
            _teams.Object,
            _companies.Object,
            _users.Object,
            _unitOfWork.Object,
            TestAccessPolicy.Create(_companies.Object, _members.Object, _teams, _schedules, _companyClock, () => _scheduleStore),
            new ScheduleResolver(),
            _companyClock,
            _clock.Object,
            new ReviewInsertInfoValidator(),
            NullLogger<ApprovalService>.Instance,
            _justifications,
            NoHolidays.Loader);
    }

    private void AddMember(long memberId, long userId, string name, long positionId, Dictionary<long, Position> positions)
    {
        _memberStore.Add(new Member
        {
            MemberId = memberId, CompanyId = COMPANY, UserId = userId, Status = MemberStatus.Active,
            ActiveSince = new DateOnly(2026, 1, 1), User = new User { UserId = userId, Name = name }
        });
        _positionHistory.Add(new MemberPosition
        {
            MemberId = memberId, PositionId = positionId, EffectiveFrom = new DateOnly(2026, 1, 1), Position = positions[positionId]
        });
    }

    private static void SetPunchId(Punch punch, long id) =>
        typeof(Punch).GetProperty(nameof(Punch.PunchId))!.SetValue(punch, id);

    private Punch AddPunch(long memberId, DateOnly date, string time, PunchStatus status = PunchStatus.Valid,
        PunchKind kind = PunchKind.Normal, long? replaces = null)
    {
        var punchedAt = _companyClock.ToUtc(date, TimeOnly.Parse(time), TIME_ZONE);
        var initial = status is PunchStatus.Valid or PunchStatus.Superseded ? PunchStatus.Valid : PunchStatus.Pending;
        var reason = kind switch { PunchKind.Manual => PendingReason.Manual, PunchKind.Offline => PendingReason.Offline, _ => PendingReason.OutsideWorkday };
        var punch = Punch.Create(COMPANY, memberId, ++_lastNsr, kind, punchedAt, date, punchedAt, initial,
            initial == PunchStatus.Pending ? reason : null, _memberStore.Single(m => m.MemberId == memberId).UserId,
            justification: kind == PunchKind.Manual ? "Esqueci de marcar" : null, replacesPunchId: replaces,
            clientId: kind == PunchKind.Offline ? Guid.NewGuid() : null);
        if (status != initial)
            punch.ChangeStatus(status, ANA_USER, null, NOW.AddDays(-1));
        SetPunchId(punch, 500 + _store.Count);
        _store.Add(punch);
        return punch;
    }

    private void AddFullDay(long memberId, DateOnly date)
    {
        AddPunch(memberId, date, "08:00");
        AddPunch(memberId, date, "12:00");
        AddPunch(memberId, date, "13:00");
        AddPunch(memberId, date, "17:00");
    }

    /// <summary>
    /// Ana (responsável) marca seg–qua; João (gerente) marca seg–qua e tem uma offline pendente na terça; Maria marca
    /// segunda, tem uma manual pendente na terça e nada na quarta; Pedro não marca nada.
    /// </summary>
    private (Punch MariaManual, Punch JoaoOffline) Scenario()
    {
        foreach (var day in new[] { MON, TUE, WED })
        {
            AddFullDay(ANA, day);
            AddFullDay(JOAO, day);
        }
        var joaoOffline = AddPunch(JOAO, TUE, "18:30", PunchStatus.Pending, PunchKind.Offline);
        AddFullDay(MARIA, MON);
        var mariaManual = AddPunch(MARIA, TUE, "08:00", PunchStatus.Pending, PunchKind.Manual);
        return (mariaManual, joaoOffline);
    }

    private static PanelQuery Range(DateOnly start, DateOnly end, string? type = null, long? positionId = null, long? teamId = null) => new()
    {
        Start = start.ToString("yyyy-MM-dd"), End = end.ToString("yyyy-MM-dd"), Type = type, PositionId = positionId, TeamId = teamId
    };

    private static IEnumerable<(DateOnly Date, string Name, string Situation)> Flatten(IEnumerable<PendingPanelDay> days) =>
        days.SelectMany(d => d.Members.Select(m => (d.Date, m.Name, m.Situation)));

    // ---------- Painel ----------

    [Fact]
    public async Task GetPanelAsync_ShouldListMissingAndPendingByDayDescendingAndMembersByName_WhenOwner()
    {
        Scenario();

        var panel = await _sut.GetPanelAsync(COMPANY, ANA_USER, Range(MON, WED));

        // Hoje (quarta) está em curso: sem marcação não é pendência (011, R-03).
        panel.Select(d => d.Date).Should().Equal(TUE, MON);
        Flatten(panel).Should().Equal(
            (TUE, "João Lima", "pending"),
            (TUE, "Maria Souza", "pending"),
            (TUE, "Pedro Alves", "missing"),
            (MON, "Pedro Alves", "missing"));

        var maria = panel.Single(d => d.Date == TUE).Members.Single(m => m.MemberId == MARIA);
        maria.Position.Should().Be("Atendente");
        maria.IsWorkDay.Should().BeTrue();
        maria.Punches.Should().ContainSingle().Which.Should().Match<PunchInfo>(p =>
            p.Kind == "manual" && p.Status == "pending" && p.PendingReason == "manual" && p.Justification == "Esqueci de marcar");
    }

    [Theory]
    [InlineData("missing", 2)]
    [InlineData("pending", 2)]
    [InlineData("incomplete", 0)]
    [InlineData("all", 4)]
    [InlineData(null, 4)]
    public async Task GetPanelAsync_ShouldFilterByType(string? type, int expected)
    {
        Scenario();

        var panel = await _sut.GetPanelAsync(COMPANY, ANA_USER, Range(MON, WED, type));

        var entries = Flatten(panel).ToList();
        entries.Should().HaveCount(expected);
        if (type is "missing" or "pending" or "incomplete" && expected > 0)
            entries.Should().OnlyContain(e => e.Situation == type);
    }

    [Fact]
    public async Task GetPanelAsync_ShouldFilterByPosition()
    {
        Scenario();

        var panel = await _sut.GetPanelAsync(COMPANY, ANA_USER, Range(MON, WED, positionId: ATENDENTE));

        Flatten(panel).Select(e => e.Name).Distinct().Should().BeEquivalentTo("João Lima", "Maria Souza");
    }

    [Fact]
    public async Task GetPanelAsync_ShouldFilterByTeam_WhenOwner()
    {
        Scenario();

        var panel = await _sut.GetPanelAsync(COMPANY, ANA_USER, Range(MON, WED, teamId: CAIXA_TEAM));

        Flatten(panel).Select(e => e.Name).Distinct().Should().Equal("Pedro Alves");
    }

    [Fact]
    public async Task GetPanelAsync_ShouldFilterByManagedTeam_WhenManager()
    {
        Scenario();

        var panel = await _sut.GetPanelAsync(COMPANY, JOAO_USER, Range(MON, WED, teamId: ATENDIMENTO_TEAM));

        Flatten(panel).Select(e => e.Name).Distinct().Should().Equal("Maria Souza");
    }

    [Fact]
    public async Task GetPanelAsync_ShouldThrowForbidden_WhenManagerFiltersByTeamHeDoesNotManage()
    {
        Scenario();

        var act = () => _sut.GetPanelAsync(COMPANY, JOAO_USER, Range(MON, WED, teamId: CAIXA_TEAM));

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task GetPanelAsync_ShouldThrowNotFound_WhenTeamFilterDoesNotExist()
    {
        var act = () => _sut.GetPanelAsync(COMPANY, ANA_USER, Range(MON, WED, teamId: 999));

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task GetPanelAsync_ShouldRestrictToManagedTeamsAndHideManagerHimself_WhenManager()
    {
        Scenario();

        var panel = await _sut.GetPanelAsync(COMPANY, JOAO_USER, Range(MON, WED));

        Flatten(panel).Select(e => e.Name).Distinct().Should().Equal("Maria Souza");
    }

    [Fact]
    public async Task GetPanelAsync_ShouldDropMember_WhenRemovedFromTheManagedTeam()
    {
        Scenario();
        _teams.Collaborators.Single(l => l.MemberId == MARIA).Remove(ANA_USER, NOW);

        var panel = await _sut.GetPanelAsync(COMPANY, JOAO_USER, Range(MON, WED));

        panel.Should().BeEmpty();
    }

    // ---------- Painel: equipes atuais do membro (A-10 da revisão T065) ----------

    private const long ABERTURA_TEAM = 62;
    private const long ENTREGA_TEAM = 63;

    private static IEnumerable<PendingPanelMember> EntriesOf(IEnumerable<PendingPanelDay> days, long memberId) =>
        days.SelectMany(d => d.Members).Where(m => m.MemberId == memberId);

    [Fact]
    public async Task GetPanelAsync_ShouldListMemberTeamsByName_InSingleBatchQuery()
    {
        Scenario();
        _teams.AddTeam(ABERTURA_TEAM, COMPANY, "Abertura");
        _teams.AddCollaborator(ABERTURA_TEAM, MARIA);

        var panel = await _sut.GetPanelAsync(COMPANY, ANA_USER, Range(MON, WED));

        var maria = EntriesOf(panel, MARIA).ToList();
        maria.Should().HaveCount(1, "Maria só tem a terça pendente; a quarta é hoje");
        foreach (var entry in maria)
            entry.Teams.Select(t => (t.TeamId, t.Name)).Should().Equal(
                (ABERTURA_TEAM, "Abertura"), (ATENDIMENTO_TEAM, "Atendimento"));
        _teams.Mock.Verify(r => r.ListCollaboratorLinksOfMembersAsync(It.IsAny<IEnumerable<long>>()), Times.Once);
    }

    [Fact]
    public async Task GetPanelAsync_ShouldNotListTeam_WhenCollaboratorLinkWasRemoved()
    {
        Scenario();
        _teams.AddCollaborator(ATENDIMENTO_TEAM, PEDRO).Remove(ANA_USER, NOW);

        var panel = await _sut.GetPanelAsync(COMPANY, ANA_USER, Range(MON, WED));

        EntriesOf(panel, PEDRO).Should().NotBeEmpty()
            .And.OnlyContain(m => m.Teams.Select(t => t.TeamId).SequenceEqual(new[] { CAIXA_TEAM }));
    }

    [Fact]
    public async Task GetPanelAsync_ShouldNotListTeam_WhenTeamWasDeleted()
    {
        Scenario();
        _teams.AddTeam(ENTREGA_TEAM, COMPANY, "Entrega").Delete(ANA_USER, NOW);
        _teams.AddCollaborator(ENTREGA_TEAM, PEDRO);

        var panel = await _sut.GetPanelAsync(COMPANY, ANA_USER, Range(MON, WED));

        EntriesOf(panel, PEDRO).Should().NotBeEmpty()
            .And.OnlyContain(m => m.Teams.Select(t => t.TeamId).SequenceEqual(new[] { CAIXA_TEAM }));
    }

    [Fact]
    public async Task GetPanelAsync_ShouldReturnEmptyTeams_WhenMemberHasNoTeam()
    {
        Scenario();
        _teams.Collaborators.Single(l => l.MemberId == PEDRO).Remove(ANA_USER, NOW);

        var panel = await _sut.GetPanelAsync(COMPANY, ANA_USER, Range(MON, WED));

        EntriesOf(panel, PEDRO).Should().NotBeEmpty()
            .And.OnlyContain(m => m.Teams != null && m.Teams.Count == 0);
    }

    [Fact]
    public async Task GetPanelAsync_ShouldListAllMemberTeams_IncludingTeamsNotManaged_WhenManager()
    {
        Scenario();
        _teams.AddCollaborator(CAIXA_TEAM, MARIA);

        var panel = await _sut.GetPanelAsync(COMPANY, JOAO_USER, Range(MON, WED));

        EntriesOf(panel, MARIA).Should().NotBeEmpty()
            .And.OnlyContain(m => m.Teams.Select(t => t.Name).SequenceEqual(new[] { "Atendimento", "Caixa" }));
    }

    [Fact]
    public async Task GetPanelAsync_ShouldNeverListMissing_WhenPositionDoesNotRecordPunches()
    {
        // Caixa deixa de registrar ponto a partir de terça (vigência): segunda continua faltando, terça e quarta não.
        var noPunch = ScheduleFactory.NoPunch(COMPANY, CAIXA, TUE, ANA_USER, NOW);
        noPunch.ScheduleId = 99;
        _scheduleStore.Add(noPunch);
        Scenario();

        var panel = await _sut.GetPanelAsync(COMPANY, ANA_USER, Range(MON, WED, "missing"));

        Flatten(panel).Where(e => e.Name == "Pedro Alves").Should().Equal((MON, "Pedro Alves", "missing"));
    }

    [Fact]
    public async Task GetPanelAsync_ShouldStillListOldPendingPunch_WhenPositionStoppedRecordingPunches()
    {
        var pending = AddPunch(PEDRO, TUE, "08:00", PunchStatus.Pending, PunchKind.Manual);
        var noPunch = ScheduleFactory.NoPunch(COMPANY, CAIXA, MON, ANA_USER, NOW);
        noPunch.ScheduleId = 99;
        _scheduleStore.Add(noPunch);

        var panel = await _sut.GetPanelAsync(COMPANY, ANA_USER, Range(MON, WED));

        Flatten(panel).Where(e => e.Name == "Pedro Alves").Should().Equal((TUE, "Pedro Alves", "pending"));
        var approved = await _sut.ApproveAsync(COMPANY, ANA_USER, pending.PunchId, null);
        approved.Status.Should().Be("approved");
    }

    [Fact]
    public async Task GetPanelAsync_ShouldThrowForbidden_WhenRegularMember()
    {
        var act = () => _sut.GetPanelAsync(COMPANY, MARIA_USER, Range(MON, WED));

        await act.Should().ThrowAsync<ForbiddenException>().WithMessage(ApprovalService.PANEL_FORBIDDEN_MESSAGE);
    }

    [Fact]
    public async Task GetPanelAsync_ShouldThrowValidation_WhenTypeIsInvalid()
    {
        var act = () => _sut.GetPanelAsync(COMPANY, ANA_USER, Range(MON, WED, "late"));

        await act.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task GetPanelAsync_ShouldLeaveDeactivatedMemberOut_FromDeactivationDayOn()
    {
        Scenario();
        var pedro = _memberStore.Single(m => m.MemberId == PEDRO);
        pedro.Status = MemberStatus.Inactive;
        pedro.DeactivatedAt = _companyClock.ToUtc(TUE, new TimeOnly(10, 0), TIME_ZONE);

        var panel = await _sut.GetPanelAsync(COMPANY, ANA_USER, Range(MON, WED));

        Flatten(panel).Where(e => e.Name == "Pedro Alves").Should().ContainSingle().Which.Date.Should().Be(MON);
    }

    [Fact]
    public async Task GetPanelAsync_ShouldIgnoreDaysBeforeActiveSince()
    {
        _memberStore.Single(m => m.MemberId == PEDRO).ActiveSince = TUE;

        var panel = await _sut.GetPanelAsync(COMPANY, ANA_USER, Range(MON, WED, "missing"));

        Flatten(panel).Where(e => e.Name == "Pedro Alves").Should().ContainSingle().Which.Date.Should().Be(TUE);
    }

    [Fact]
    public async Task GetPanelAsync_ShouldNotReportMissing_ForTodayOrFutureDays()
    {
        var panel = await _sut.GetPanelAsync(COMPANY, ANA_USER, Range(TUE, WED.AddDays(2), "missing"));

        panel.Select(d => d.Date).Should().Equal(TUE);
    }

    // ---------- Dia incompleto (011, US2) ----------

    [Fact]
    public async Task GetPanelAsync_ShouldListIncomplete_WhenPastDayHasThreeValidPunchesAndNonePending()
    {
        // Defeito relatado em produção: 3 marcações válidas, nenhuma pendente → o dia sumia do painel.
        AddPunch(MARIA, TUE, "08:00");
        AddPunch(MARIA, TUE, "12:00");
        AddPunch(MARIA, TUE, "13:00");

        var panel = await _sut.GetPanelAsync(COMPANY, ANA_USER, Range(TUE, TUE));

        var maria = EntriesOf(panel, MARIA).Should().ContainSingle().Subject;
        maria.Situation.Should().Be(PendingPanelMember.SITUATION_INCOMPLETE);
        maria.Punches.Should().HaveCount(3);
    }

    [Fact]
    public async Task GetPanelAsync_ShouldFilterIncomplete_WhenTypeIsIncomplete()
    {
        Scenario();
        AddPunch(PEDRO, MON, "08:00");

        var panel = await _sut.GetPanelAsync(COMPANY, ANA_USER, Range(MON, WED, PanelQuery.TYPE_INCOMPLETE));

        Flatten(panel).Should().Equal((MON, "Pedro Alves", "incomplete"));
    }

    [Fact]
    public async Task GetPanelAsync_ShouldListPendingOnce_WhenDayIsAlsoIncomplete()
    {
        AddPunch(MARIA, TUE, "08:00");
        AddPunch(MARIA, TUE, "12:00");
        AddPunch(MARIA, TUE, "13:00");
        AddPunch(MARIA, TUE, "17:00", PunchStatus.Pending, PunchKind.Manual);

        var panel = await _sut.GetPanelAsync(COMPANY, ANA_USER, Range(TUE, TUE));

        EntriesOf(panel, MARIA).Should().ContainSingle().Which.Situation.Should().Be(PendingPanelMember.SITUATION_PENDING);
    }

    [Fact]
    public async Task GetPanelAsync_ShouldNotListToday_WhenTodayIsOnlyIncomplete()
    {
        AddPunch(MARIA, WED, "08:00");

        var panel = await _sut.GetPanelAsync(COMPANY, ANA_USER, Range(WED, WED));

        EntriesOf(panel, MARIA).Should().BeEmpty("o dia de hoje ainda está em curso");
    }

    [Fact]
    public async Task GetPanelAsync_ShouldListToday_WhenTodayHasPendingPunch()
    {
        AddPunch(MARIA, WED, "08:00", PunchStatus.Pending, PunchKind.Manual);

        var panel = await _sut.GetPanelAsync(COMPANY, ANA_USER, Range(WED, WED));

        EntriesOf(panel, MARIA).Should().ContainSingle().Which.Situation.Should().Be(PendingPanelMember.SITUATION_PENDING);
    }

    // ---------- Aprovação / rejeição ----------

    [Fact]
    public async Task ApproveAsync_ShouldApprovePendingPunchAndRecordReviewer_WhenOwner()
    {
        var (mariaManual, _) = Scenario();

        var info = await _sut.ApproveAsync(COMPANY, ANA_USER, mariaManual.PunchId, new ReviewInsertInfo { Note = " ok " });

        info.Status.Should().Be("approved");
        info.CountsAsWorked.Should().BeTrue("aprovada passa a contar nas horas");
        info.Review!.By.Should().Be("Ana Silva");
        info.Review.At.Should().Be(NOW);
        info.Review.Note.Should().Be("ok");
        _changes.Should().ContainSingle().Which.Should().Match<PunchStatusChange>(c =>
            c.PunchId == mariaManual.PunchId && c.FromStatus == PunchStatus.Pending && c.ToStatus == PunchStatus.Approved &&
            c.ChangedByUserId == ANA_USER && c.ChangedAt == NOW && c.Note == "ok");
        _unitOfWork.Verify(u => u.CommitAsync(), Times.Once);
    }

    [Fact]
    public async Task RejectAsync_ShouldRejectWithReason_WhenManagerOfMembersTeam()
    {
        var (mariaManual, _) = Scenario();

        var info = await _sut.RejectAsync(COMPANY, JOAO_USER, mariaManual.PunchId, new ReviewInsertInfo { Note = "Não estava na loja." });

        info.Status.Should().Be("rejected");
        info.CountsAsWorked.Should().BeFalse();
        info.Review!.By.Should().Be("João Lima");
        _changes.Single().Note.Should().Be("Não estava na loja.");
    }

    [Fact]
    public async Task ApproveAsync_ShouldThrowForbidden_WhenManagerReviewsOwnPunch()
    {
        var (_, joaoOffline) = Scenario();

        var act = () => _sut.ApproveAsync(COMPANY, JOAO_USER, joaoOffline.PunchId, null);

        await act.Should().ThrowAsync<ForbiddenException>().WithMessage(ApprovalService.OWN_PUNCH_MESSAGE);
        joaoOffline.Status.Should().Be(PunchStatus.Pending);
    }

    [Fact]
    public async Task ApproveAsync_ShouldThrowForbidden_WhenManagerReviewsMemberOutsideHisTeams()
    {
        var pedroPending = AddPunch(PEDRO, TUE, "09:00", PunchStatus.Pending, PunchKind.Manual);

        var act = () => _sut.ApproveAsync(COMPANY, JOAO_USER, pedroPending.PunchId, null);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task ApproveAsync_ShouldThrowForbidden_WhenRegularMember()
    {
        var (_, joaoOffline) = Scenario();

        var act = () => _sut.ApproveAsync(COMPANY, MARIA_USER, joaoOffline.PunchId, null);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task ApproveAsync_ShouldAllowOwnerToApproveOwnPunch()
    {
        var anaSaturday = AddPunch(ANA, new DateOnly(2026, 11, 21), "09:00", PunchStatus.Pending);

        var info = await _sut.ApproveAsync(COMPANY, ANA_USER, anaSaturday.PunchId, null);

        info.Status.Should().Be("approved");
    }

    [Theory]
    [InlineData(PunchStatus.Approved)]
    [InlineData(PunchStatus.Rejected)]
    [InlineData(PunchStatus.Cancelled)]
    [InlineData(PunchStatus.Valid)]
    public async Task ApproveAsync_ShouldThrowConflict_WhenPunchIsNotPending(PunchStatus status)
    {
        var punch = AddPunch(MARIA, TUE, "08:00", status, PunchKind.Manual);

        var act = () => _sut.ApproveAsync(COMPANY, ANA_USER, punch.PunchId, null);

        await act.Should().ThrowAsync<ConflictException>().WithMessage(ApprovalService.NOT_PENDING_MESSAGE);
        _unitOfWork.Verify(u => u.BeginTransactionAsync(), Times.Never);
    }

    [Fact]
    public async Task ApproveAsync_ShouldThrowConflictAndRollback_WhenAnotherReviewerWasFaster()
    {
        var (mariaManual, _) = Scenario();
        _punches.Setup(r => r.UpdateStatusAsync(It.IsAny<Punch>(), It.IsAny<PunchStatusChange>())).ReturnsAsync(false);

        var act = () => _sut.ApproveAsync(COMPANY, ANA_USER, mariaManual.PunchId, null);

        await act.Should().ThrowAsync<ConflictException>().WithMessage("Esta marcação já foi decidida.");
        _unitOfWork.Verify(u => u.RollbackAsync(), Times.Once);
        _unitOfWork.Verify(u => u.CommitAsync(), Times.Never);
    }

    [Fact]
    public async Task RejectAsync_ShouldThrowConflict_WhenAnotherManagerAlreadyDecided()
    {
        // Maria entra também na equipe Caixa, gerida por Pedro: os dois gerentes veem a mesma pendência.
        var (mariaManual, _) = Scenario();
        _teams.AddManager(CAIXA_TEAM, PEDRO);
        _teams.AddCollaborator(CAIXA_TEAM, MARIA);

        await _sut.ApproveAsync(COMPANY, JOAO_USER, mariaManual.PunchId, null);
        var act = () => _sut.RejectAsync(COMPANY, PEDRO_USER, mariaManual.PunchId, null);

        await act.Should().ThrowAsync<ConflictException>().WithMessage("Esta marcação já foi decidida.");
        mariaManual.Status.Should().Be(PunchStatus.Approved);
    }

    [Fact]
    public async Task ApproveAsync_ShouldSupersedeOriginalInSameTransaction_WhenApprovingCorrection()
    {
        var original = AddPunch(MARIA, MON, "08:30");
        var correction = AddPunch(MARIA, MON, "08:00", PunchStatus.Pending, PunchKind.Manual, replaces: original.PunchId);

        var info = await _sut.ApproveAsync(COMPANY, ANA_USER, correction.PunchId, null);

        info.Status.Should().Be("approved");
        original.Status.Should().Be(PunchStatus.Superseded);
        original.CountsAsWorked.Should().BeFalse();
        _changes.Select(c => (c.PunchId, c.FromStatus, c.ToStatus)).Should().Equal(
            (correction.PunchId, PunchStatus.Pending, PunchStatus.Approved),
            (original.PunchId, PunchStatus.Valid, PunchStatus.Superseded));
        _changes.Last().Note.Should().Contain(correction.Nsr.ToString());
        _unitOfWork.Verify(u => u.BeginTransactionAsync(), Times.Once);
        _unitOfWork.Verify(u => u.CommitAsync(), Times.Once);
    }

    [Fact]
    public async Task RejectAsync_ShouldKeepOriginal_WhenRejectingCorrection()
    {
        var original = AddPunch(MARIA, MON, "08:30");
        var correction = AddPunch(MARIA, MON, "08:00", PunchStatus.Pending, PunchKind.Manual, replaces: original.PunchId);

        await _sut.RejectAsync(COMPANY, ANA_USER, correction.PunchId, null);

        original.Status.Should().Be(PunchStatus.Valid);
        _changes.Should().ContainSingle();
    }

    [Fact]
    public async Task ApproveAsync_ShouldThrowConflictAndRollback_WhenOriginalWasAlreadySuperseded()
    {
        var original = AddPunch(MARIA, MON, "08:30", PunchStatus.Superseded);
        var correction = AddPunch(MARIA, MON, "08:00", PunchStatus.Pending, PunchKind.Manual, replaces: original.PunchId);

        var act = () => _sut.ApproveAsync(COMPANY, ANA_USER, correction.PunchId, null);

        await act.Should().ThrowAsync<ConflictException>().WithMessage(ApprovalService.ORIGINAL_UNAVAILABLE_MESSAGE);
        _unitOfWork.Verify(u => u.RollbackAsync(), Times.Once);
        _unitOfWork.Verify(u => u.CommitAsync(), Times.Never);
    }

    [Fact]
    public async Task ApproveAsync_ShouldThrowValidation_WhenNoteIsTooLong()
    {
        var (mariaManual, _) = Scenario();

        var act = () => _sut.ApproveAsync(COMPANY, ANA_USER, mariaManual.PunchId, new ReviewInsertInfo { Note = new string('x', 501) });

        (await act.Should().ThrowAsync<ValidationException>()).Which.Errors.Should().ContainSingle(e => e.Field == "note");
    }

    [Fact]
    public async Task ApproveAsync_ShouldThrowNotFound_WhenPunchDoesNotExist()
    {
        var act = () => _sut.ApproveAsync(COMPANY, ANA_USER, 999_999, null);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    // ---------- Justificativa de dia (012) ----------

    [Fact]
    public async Task GetPanelAsync_ShouldListPendingJustification_WhenDayHasNoPendingPunch()
    {
        Scenario();
        var request = _justifications.Add(DayJustification.Create(
            COMPANY, PEDRO, MON, JustificationType.Medical, "Consulta", PEDRO, approved: false, NOW));

        var panel = await _sut.GetPanelAsync(COMPANY, ANA_USER, Range(MON, WED));

        var pedro = panel.Single(d => d.Date == MON).Members.Single(m => m.MemberId == PEDRO);
        pedro.Situation.Should().Be("pending", "o pedido aguardando vira pendência mesmo sem marcações");
        pedro.Punches.Should().BeEmpty();
        pedro.Justification.Should().NotBeNull();
        pedro.Justification!.JustificationId.Should().Be(request.DayJustificationId);
        pedro.Justification.Status.Should().Be("pending");
        pedro.Justification.Type.Should().Be("medical");
        pedro.Justification.Note.Should().Be("Consulta");
        pedro.Justification.CreatedBy.Name.Should().Be("Pedro Alves");
        (await _sut.GetPanelAsync(COMPANY, ANA_USER, Range(MON, WED, type: "pending")))
            .SelectMany(d => d.Members).Should().Contain(m => m.MemberId == PEDRO);
        (await _sut.GetPanelAsync(COMPANY, ANA_USER, Range(MON, WED, type: "missing")))
            .Where(d => d.Date == MON).SelectMany(d => d.Members).Should().NotContain(m => m.MemberId == PEDRO);
    }

    [Fact]
    public async Task GetPanelAsync_ShouldDropDay_WhenJustificationIsApproved()
    {
        Scenario();
        _justifications.Add(DayJustification.Create(COMPANY, PEDRO, MON, JustificationType.DayOff, null, ANA, approved: true, NOW));

        var panel = await _sut.GetPanelAsync(COMPANY, ANA_USER, Range(MON, WED));

        Flatten(panel).Should().NotContain((MON, "Pedro Alves", "missing"));
        Flatten(panel).Should().Contain((TUE, "Pedro Alves", "missing"));
        _justifications.ListActiveCalls.Should().Be(1, "carregadas em lote");
    }

    [Fact]
    public async Task GetPanelAsync_ShouldNotShowPendingJustification_ToManagerOfAnotherTeam()
    {
        _justifications.Add(DayJustification.Create(COMPANY, PEDRO, MON, JustificationType.Medical, null, PEDRO, approved: false, NOW));

        var panel = await _sut.GetPanelAsync(COMPANY, JOAO_USER, Range(MON, WED));

        panel.SelectMany(d => d.Members).Should().NotContain(m => m.MemberId == PEDRO);
    }
}
