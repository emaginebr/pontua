using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.Domain.Validators;
using Pontua.DTO.Common;
using Pontua.DTO.Punches;
using Pontua.DTO.Teams;
using Pontua.Infra.Interfaces.Repository;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Domain;

/// <summary>
/// Visão de equipes (003, US4; research R-08): contadores por equipe, grupo "Sem equipe", situação do dia de cada
/// colaborador e escopo do gerente, com a <see cref="CompanyAccessPolicy"/> real sobre dados em memória.
/// </summary>
public class TeamOverviewServiceTests
{
    /// <summary>Quarta-feira, 25/11/2026 15:00 em São Paulo (UTC−3).</summary>
    private static readonly DateTime NOW = new(2026, 11, 25, 18, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly TODAY = new(2026, 11, 25);
    private static readonly DateOnly SINCE = new(2026, 1, 1);
    private const string TIME_ZONE = "America/Sao_Paulo";

    private const long COMPANY = 3;
    private const long ANA_USER = 7;    // responsável, sem equipe, marcou o dia todo
    private const long JOAO_USER = 8;   // gerente de Suporte (não colaborador), marcou o dia todo
    private const long CAIO_USER = 9;   // Suporte e Vendas: dia completo + 1 pendente de ontem
    private const long DUDA_USER = 10;  // Suporte: só a entrada (trabalhando)
    private const long BIA_USER = 11;   // Suporte: sem marcação (faltando)
    private const long DIEGO_USER = 12; // Vendas: cargo Diretoria (não registra ponto)
    private const long ZECA_USER = 13;  // Vendas: sem cargo (sem jornada → folga)
    private const long BETO_USER = 14;  // sem equipe, sem marcação
    private const long RUI_USER = 15;   // inativo
    private const long ANA = 20;
    private const long JOAO = 21;
    private const long CAIO = 22;
    private const long DUDA = 23;
    private const long BIA = 24;
    private const long DIEGO = 25;
    private const long ZECA = 26;
    private const long BETO = 27;
    private const long RUI = 28;
    private const long ATENDENTE = 41;
    private const long DIRETORIA = 42;
    private const long SUPORTE = 60;
    private const long VENDAS = 61;

    private readonly Mock<IMemberRepository<Member, MemberPosition>> _members = new();
    private readonly Mock<IScheduleRepository<Schedule>> _schedules = new();
    private readonly Mock<IPunchRepository<Punch, PunchStatusChange>> _punches = new();
    private readonly Mock<ICompanyRepository<Company>> _companies = new();
    private readonly Mock<IClock> _clock = new();

    private readonly List<Member> _memberStore = new();
    private readonly List<MemberPosition> _positionHistory = new();
    private readonly List<Schedule> _scheduleStore = new();
    private readonly List<Punch> _store = new();
    private readonly TeamStore _teams;
    private readonly JustificationStore _justifications = new();
    private readonly HolidayStore _holidays = new();
    private readonly CompanyClock _companyClock;
    private long _lastNsr;

    private readonly ICompanyAccessPolicy _accessPolicy;
    private readonly TeamOverviewService _sut;

    public TeamOverviewServiceTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(NOW);
        _companyClock = new CompanyClock(_clock.Object);
        _teams = new TeamStore(() => _memberStore);
        _companies.Setup(r => r.GetByIdAsync(COMPANY)).ReturnsAsync(new Company
        {
            CompanyId = COMPANY, Name = "Padaria Sol", OwnerUserId = ANA_USER, TimeZone = TIME_ZONE
        });

        var atendente = new Position { PositionId = ATENDENTE, CompanyId = COMPANY, Name = "Atendente" };
        var diretoria = new Position { PositionId = DIRETORIA, CompanyId = COMPANY, Name = "Diretoria" };
        AddMember(ANA, ANA_USER, "Ana Silva", atendente);
        AddMember(JOAO, JOAO_USER, "João Lima", atendente);
        AddMember(CAIO, CAIO_USER, "Caio Reis", atendente);
        AddMember(DUDA, DUDA_USER, "Duda Melo", atendente);
        AddMember(BIA, BIA_USER, "Bia Costa", atendente);
        AddMember(DIEGO, DIEGO_USER, "Diego Paz", diretoria);
        AddMember(ZECA, ZECA_USER, "Zeca Lopes", null);
        AddMember(BETO, BETO_USER, "Beto Dias", atendente);
        AddMember(RUI, RUI_USER, "Rui Prado", atendente, MemberStatus.Inactive);

        _members.Setup(r => r.GetByIdAsync(COMPANY, It.IsAny<long>()))
            .ReturnsAsync((long _, long id) => _memberStore.FirstOrDefault(m => m.MemberId == id));
        _members.Setup(r => r.GetByCompanyAndUserAsync(COMPANY, It.IsAny<long>()))
            .ReturnsAsync((long _, long userId) => _memberStore.FirstOrDefault(m => m.UserId == userId));
        _members.Setup(r => r.ListByCompanyAsync(COMPANY)).ReturnsAsync(() => _memberStore.ToList());
        _members.Setup(r => r.ListPositionHistoryAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((IEnumerable<long> ids) => _positionHistory.Where(mp => ids.Contains(mp.MemberId)).ToList());
        _members.Setup(r => r.GetPositionIdOnAsync(It.IsAny<long>(), It.IsAny<DateOnly>()))
            .ReturnsAsync((long id, DateOnly date) => _positionHistory
                .Where(mp => mp.MemberId == id && mp.EffectiveFrom <= date).MaxBy(mp => mp.EffectiveFrom)?.PositionId);

        // Atendente: seg–sex (4 períodos, 480 min). Diretoria: deixou de registrar ponto em 01/11.
        AddSchedule(ScheduleFactory.Create(ScheduleFactory.DefaultWeekly(), COMPANY, ATENDENTE, null, SINCE, ANA_USER, NOW));
        AddSchedule(ScheduleFactory.Create(ScheduleFactory.DefaultWeekly(), COMPANY, DIRETORIA, null, SINCE, ANA_USER, NOW));
        AddSchedule(ScheduleFactory.NoPunch(COMPANY, DIRETORIA, new DateOnly(2026, 11, 1), ANA_USER, NOW));
        _schedules.Setup(r => r.ListByMembersAsync(It.IsAny<IEnumerable<long>>())).ReturnsAsync(new List<Schedule>());
        _schedules.Setup(r => r.ListByPositionsAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((IEnumerable<long> ids) => _scheduleStore.Where(s => ids.Contains(s.PositionId!.Value)).ToList());

        _punches.Setup(r => r.ListByCompanyAsync(COMPANY, It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<IEnumerable<long>?>()))
            .ReturnsAsync((long _, DateOnly start, DateOnly end, IEnumerable<long>? ids) => _store
                .Where(p => p.WorkDate >= start && p.WorkDate <= end && (ids == null || ids.Contains(p.MemberId)))
                .OrderBy(p => p.PunchedAt).ToList());
        _punches.Setup(r => r.CountPendingByMembersAsync(COMPANY, It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((long _, IEnumerable<long> ids) => _store
                .Where(p => ids.Contains(p.MemberId) && p.Status == PunchStatus.Pending)
                .GroupBy(p => p.MemberId)
                .ToDictionary(g => g.Key, g => g.Count()));

        // Suporte: gerente João; colaboradores Caio, Duda, Bia. Vendas: sem gerente; Caio, Diego, Zeca.
        _teams.AddTeam(SUPORTE, COMPANY, "Suporte");
        _teams.AddTeam(VENDAS, COMPANY, "Vendas");
        _teams.AddManager(SUPORTE, JOAO);
        foreach (var id in new[] { CAIO, DUDA, BIA })
            _teams.AddCollaborator(SUPORTE, id);
        foreach (var id in new[] { CAIO, DIEGO, ZECA })
            _teams.AddCollaborator(VENDAS, id);

        FullDay(ANA);
        FullDay(JOAO);
        FullDay(CAIO);
        AddPunch(CAIO, TODAY.AddDays(-1), "09:00", PunchStatus.Pending);
        AddPunch(DUDA, TODAY, "08:00");

        _punches.Setup(r => r.ListByMemberAsync(It.IsAny<long>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>()))
            .ReturnsAsync((long memberId, DateOnly start, DateOnly end) => _store
                .Where(p => p.MemberId == memberId && p.WorkDate >= start && p.WorkDate <= end)
                .OrderBy(p => p.PunchedAt).ToList());

        var accessPolicy = _accessPolicy = TestAccessPolicy.Create(_companies.Object, _members.Object, _teams, _schedules, _companyClock, () => _scheduleStore);
        _sut = new TeamOverviewService(
            _teams.Object,
            _members.Object,
            _schedules.Object,
            _punches.Object,
            _companies.Object,
            accessPolicy,
            new ScheduleResolver(),
            _companyClock,
            _justifications,
            _holidays.CreateLoader(_teams.Object, _companyClock));
    }

    private void AddMember(long memberId, long userId, string name, Position? position, MemberStatus status = MemberStatus.Active)
    {
        _memberStore.Add(new Member
        {
            MemberId = memberId, CompanyId = COMPANY, UserId = userId, Status = status, ActiveSince = SINCE,
            DeactivatedAt = status == MemberStatus.Inactive ? NOW.AddDays(-10) : null,
            User = new User { UserId = userId, Name = name }
        });
        if (position != null)
        {
            _positionHistory.Add(new MemberPosition
            {
                MemberId = memberId, PositionId = position.PositionId, EffectiveFrom = SINCE, Position = position
            });
        }
    }

    private void AddSchedule(Schedule schedule)
    {
        schedule.ScheduleId = 90 + _scheduleStore.Count;
        _scheduleStore.Add(schedule);
    }

    private void AddPunch(long memberId, DateOnly date, string time, PunchStatus status = PunchStatus.Valid)
    {
        var punchedAt = _companyClock.ToUtc(date, TimeOnly.Parse(time), TIME_ZONE);
        var punch = Punch.Create(COMPANY, memberId, ++_lastNsr, status == PunchStatus.Pending ? PunchKind.Manual : PunchKind.Normal,
            punchedAt, date, punchedAt, status, status == PunchStatus.Pending ? PendingReason.Manual : null,
            _memberStore.Single(m => m.MemberId == memberId).UserId,
            justification: status == PunchStatus.Pending ? "Esqueci de marcar" : null);
        typeof(Punch).GetProperty(nameof(Punch.PunchId))!.SetValue(punch, 500 + _store.Count);
        _store.Add(punch);
    }

    private void FullDay(long memberId)
    {
        foreach (var time in new[] { "08:00", "12:00", "13:00", "14:00" })
            AddPunch(memberId, TODAY, time);
    }

    // ---------- Overview ----------

    [Fact]
    public async Task GetOverviewAsync_ShouldSummarizeTeamsByNameAndAppendUnassignedGroup_WhenOwner()
    {
        var overview = await _sut.GetOverviewAsync(COMPANY, ANA_USER);

        overview.Select(o => (o.TeamId, o.Name, o.Collaborators, o.MissingToday, o.PendingPunches)).Should().Equal(
            (SUPORTE, "Suporte", 3, 1, 1),
            (VENDAS, "Vendas", 3, 0, 1),
            ((long?)null, TeamOverview.UNASSIGNED_NAME, 3, 1, 0));
        overview[0].Managers.Select(m => m.Name).Should().Equal("João Lima");
        overview[2].Managers.Should().BeEmpty();
    }

    [Fact]
    public async Task GetOverviewAsync_ShouldCountCollaboratorOfTwoTeamsInBoth()
    {
        var overview = await _sut.GetOverviewAsync(COMPANY, ANA_USER);

        // Caio (1 pendência de ontem) entra nas duas equipes; pendências de qualquer data contam.
        overview.Where(o => o.TeamId != null).Should().OnlyContain(o => o.PendingPunches == 1);
    }

    [Fact]
    public async Task GetOverviewAsync_ShouldIgnoreMembersWhoDoNotRecordPunchesOrHaveNoWorkDay_InMissingToday()
    {
        var vendas = (await _sut.GetOverviewAsync(COMPANY, ANA_USER)).Single(o => o.TeamId == VENDAS);

        vendas.MissingToday.Should().Be(0, "Diego não registra ponto e Zeca não tem dia útil hoje");
    }

    [Fact]
    public async Task GetOverviewAsync_ShouldOmitUnassignedGroup_WhenEveryoneHasATeam()
    {
        foreach (var id in new[] { ANA, JOAO, BETO })
            _teams.AddCollaborator(VENDAS, id);

        var overview = await _sut.GetOverviewAsync(COMPANY, ANA_USER);

        overview.Should().NotContain(o => o.TeamId == null);
        overview.Single(o => o.TeamId == VENDAS).Collaborators.Should().Be(6);
    }

    [Fact]
    public async Task GetOverviewAsync_ShouldReturnOnlyManagedTeamsWithoutUnassignedGroup_WhenManager()
    {
        var overview = await _sut.GetOverviewAsync(COMPANY, JOAO_USER);

        overview.Should().ContainSingle().Which.TeamId.Should().Be(SUPORTE);
    }

    [Fact]
    public async Task GetOverviewAsync_ShouldThrowForbidden_WhenCommonMember()
    {
        var act = () => _sut.GetOverviewAsync(COMPANY, CAIO_USER);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task GetOverviewAsync_ShouldIgnoreRemovedLinksAndDeletedTeams()
    {
        _teams.Collaborators.Single(l => l.TeamId == SUPORTE && l.MemberId == BIA).Remove(ANA_USER, NOW);
        _teams.Teams.Single(t => t.TeamId == VENDAS).Delete(ANA_USER, NOW);

        var overview = await _sut.GetOverviewAsync(COMPANY, ANA_USER);

        overview.Select(o => o.TeamId).Should().Equal(SUPORTE, null);
        overview[0].Should().Match<TeamOverview>(o => o.Collaborators == 2 && o.MissingToday == 0);
        overview[1].Collaborators.Should().Be(6, "Ana, João, Beto, Bia, Diego e Zeca ficaram sem equipe");
    }

    // ---------- Colaboradores ----------

    [Fact]
    public async Task GetCollaboratorsAsync_ShouldReturnDaySituationByName()
    {
        var list = await _sut.GetCollaboratorsAsync(COMPANY, JOAO_USER, SUPORTE);

        list.Select(c => (c.Name, c.DaySituation, c.PunchesToday, c.PendingPunches)).Should().Equal(
            ("Bia Costa", DaySituations.MISSING, 0, 0),
            ("Caio Reis", DaySituations.COMPLETE, 4, 1),
            ("Duda Melo", DaySituations.WORKING, 1, 0));
        list.Should().OnlyContain(c => c.RecordsPunches && c.Position == "Atendente" && !c.IsManager);
    }

    [Fact]
    public async Task GetCollaboratorsAsync_ShouldReportNoPunchAndDayOff()
    {
        var list = await _sut.GetCollaboratorsAsync(COMPANY, ANA_USER, VENDAS);

        var diego = list.Single(c => c.MemberId == DIEGO);
        diego.DaySituation.Should().Be(DaySituations.NO_PUNCH);
        diego.RecordsPunches.Should().BeFalse();
        diego.Position.Should().Be("Diretoria");
        var zeca = list.Single(c => c.MemberId == ZECA);
        zeca.DaySituation.Should().Be(DaySituations.DAY_OFF);
        zeca.Position.Should().BeNull();
    }

    [Fact]
    public async Task GetCollaboratorsAsync_ShouldFlagManagerWhoIsAlsoCollaborator()
    {
        _teams.AddCollaborator(SUPORTE, JOAO);

        var list = await _sut.GetCollaboratorsAsync(COMPANY, JOAO_USER, SUPORTE);

        list.Single(c => c.MemberId == JOAO).IsManager.Should().BeTrue();
        list.Where(c => c.MemberId != JOAO).Should().OnlyContain(c => !c.IsManager);
    }

    [Fact]
    public async Task GetCollaboratorsAsync_ShouldThrowForbidden_WhenTeamIsNotManaged()
    {
        var act = () => _sut.GetCollaboratorsAsync(COMPANY, JOAO_USER, VENDAS);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task GetCollaboratorsAsync_ShouldThrowNotFound_WhenTeamDoesNotExist()
    {
        var act = () => _sut.GetCollaboratorsAsync(COMPANY, ANA_USER, 999);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task GetUnassignedAsync_ShouldListActiveMembersWithoutTeam_WhenOwner()
    {
        var list = await _sut.GetUnassignedAsync(COMPANY, ANA_USER);

        list.Select(c => (c.Name, c.DaySituation)).Should().Equal(
            ("Ana Silva", DaySituations.COMPLETE),
            ("Beto Dias", DaySituations.MISSING),
            ("João Lima", DaySituations.COMPLETE));
        list.Should().OnlyContain(c => !c.IsManager);
    }

    [Fact]
    public async Task GetUnassignedAsync_ShouldThrowForbidden_WhenManager()
    {
        var act = () => _sut.GetUnassignedAsync(COMPANY, JOAO_USER);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    // ---------- Regra da situação do dia (R-08) ----------

    [Fact]
    public async Task GetCollaboratorsAsync_ShouldBeComplete_WhenPendingPunchCoversTheLastPeriod()
    {
        // Duda: 08:00, 12:00 e 13:00 válidas + saída 14:00 pendente (manual). DayRecord continua incompleto
        // (só válidas/aprovadas), mas todos os períodos estão cobertos por marcações efetivas.
        AddPunch(DUDA, TODAY, "12:00");
        AddPunch(DUDA, TODAY, "13:00");
        AddPunch(DUDA, TODAY, "14:00", PunchStatus.Pending);

        var duda = (await _sut.GetCollaboratorsAsync(COMPANY, ANA_USER, SUPORTE)).Single(c => c.MemberId == DUDA);

        duda.DaySituation.Should().Be(DaySituations.COMPLETE);
        duda.PunchesToday.Should().Be(4);
        duda.PendingPunches.Should().Be(1);
    }

    [Fact]
    public async Task GetCollaboratorsAsync_ShouldBeWorking_WhenSomePeriodIsNotCoveredEvenWithPendingPunches()
    {
        // Duda: 08:00 válida + 12:00 pendente → Retorno e Saída sem marcação efetiva.
        AddPunch(DUDA, TODAY, "12:00", PunchStatus.Pending);

        var duda = (await _sut.GetCollaboratorsAsync(COMPANY, ANA_USER, SUPORTE)).Single(c => c.MemberId == DUDA);

        duda.DaySituation.Should().Be(DaySituations.WORKING);
        duda.PunchesToday.Should().Be(2);
    }

    [Fact]
    public async Task GetCollaboratorsAsync_ShouldBeWorking_WhenEvenNumberOfPunchesDoesNotCoverAllPeriods()
    {
        // Duda: 08:00 e 12:00 válidas (par, não incompleto) — mas Retorno e Saída ainda faltam.
        AddPunch(DUDA, TODAY, "12:00");

        var duda = (await _sut.GetCollaboratorsAsync(COMPANY, ANA_USER, SUPORTE)).Single(c => c.MemberId == DUDA);

        duda.DaySituation.Should().Be(DaySituations.WORKING);
    }

    private static readonly ResolvedPeriod[] TIMED_PERIODS =
    {
        new(1, "Entrada", new TimeOnly(8, 0)), new(2, "Pausa", new TimeOnly(12, 0)),
        new(3, "Retorno", new TimeOnly(13, 0)), new(4, "Saída", new TimeOnly(17, 0))
    };

    private static readonly ResolvedPeriod[] UNTIMED_PERIODS =
    {
        new(1, "Entrada", null), new(2, "Saída", null)
    };

    /// <summary>Avalia o dia com o <see cref="DayEvaluator"/> real: <paramref name="statuses"/> = uma marcação por hora a partir das 08:00.</summary>
    private static DayEvaluation Day(IReadOnlyList<ResolvedPeriod> periods, bool recordsPunches = true, bool isWorkDay = true,
        params PunchStatus[] statuses)
    {
        var schedule = new ResolvedSchedule
        {
            Date = TODAY, RecordsPunches = recordsPunches, IsWorkDay = isWorkDay, Periods = periods
        };
        var punches = statuses.Select((status, i) =>
        {
            var at = new DateTime(2026, 11, 25, 11 + i, 0, 0, DateTimeKind.Utc);
            var initial = status == PunchStatus.Valid ? PunchStatus.Valid : PunchStatus.Pending;
            var punch = Punch.Create(COMPANY, 1, i + 1, PunchKind.Manual, at, TODAY, at, initial,
                initial == PunchStatus.Pending ? PendingReason.Manual : null, 1, justification: "Esqueci de marcar");
            typeof(Punch).GetProperty(nameof(Punch.PunchId))!.SetValue(punch, 900 + i);
            if (status != initial)
                punch.ChangeStatus(status, 1, null, NOW);
            return punch;
        }).ToList();
        return DayEvaluator.Evaluate(TODAY, schedule, punches);
    }

    [Fact]
    public void SituationOf_ShouldFollowResearchR08Precedence()
    {
        TeamOverviewService.SituationOf(Day(TIMED_PERIODS, recordsPunches: false, isWorkDay: false, statuses: PunchStatus.Valid))
            .Should().Be(DaySituations.NO_PUNCH);
        TeamOverviewService.SituationOf(Day(TIMED_PERIODS, isWorkDay: false, statuses: new[] { PunchStatus.Valid, PunchStatus.Valid }))
            .Should().Be(DaySituations.DAY_OFF);
        TeamOverviewService.SituationOf(Day(TIMED_PERIODS)).Should().Be(DaySituations.MISSING);
        TeamOverviewService.SituationOf(Day(TIMED_PERIODS, statuses: new[] { PunchStatus.Rejected, PunchStatus.Cancelled }))
            .Should().Be(DaySituations.MISSING, "rejeitadas e canceladas não são efetivas");
    }

    [Fact]
    public void SituationOf_ShouldCountPendingPunches_WhenCheckingTimedPeriodsCoverage()
    {
        var allCovered = Day(TIMED_PERIODS, statuses: new[] { PunchStatus.Valid, PunchStatus.Approved, PunchStatus.Pending, PunchStatus.Pending });
        var oneMissing = Day(TIMED_PERIODS, statuses: new[] { PunchStatus.Valid, PunchStatus.Pending, PunchStatus.Valid });
        var withRejected = Day(TIMED_PERIODS, statuses: new[] { PunchStatus.Valid, PunchStatus.Valid, PunchStatus.Valid, PunchStatus.Rejected });

        TeamOverviewService.SituationOf(allCovered).Should().Be(DaySituations.COMPLETE);
        allCovered.Incomplete.Should().BeFalse("Valid + Approved = 2 que contam; incomplete não muda");
        TeamOverviewService.SituationOf(oneMissing).Should().Be(DaySituations.WORKING);
        TeamOverviewService.SituationOf(withRejected).Should().Be(DaySituations.WORKING, "a rejeitada não cobre a Saída");
    }

    [Fact]
    public void SituationOf_ShouldCompareCounts_WhenPeriodsHaveNoExpectedTime()
    {
        TeamOverviewService.SituationOf(Day(UNTIMED_PERIODS, statuses: new[] { PunchStatus.Valid, PunchStatus.Pending }))
            .Should().Be(DaySituations.COMPLETE);
        TeamOverviewService.SituationOf(Day(UNTIMED_PERIODS, statuses: new[] { PunchStatus.Valid, PunchStatus.Pending, PunchStatus.Valid }))
            .Should().Be(DaySituations.COMPLETE, "marcações efetivas ≥ períodos");
        TeamOverviewService.SituationOf(Day(UNTIMED_PERIODS, statuses: PunchStatus.Pending))
            .Should().Be(DaySituations.WORKING);
    }

    // ---------- Dias com pendência (011, US3) ----------

    /// <summary>Histórico real (<see cref="PunchService"/>) sobre os mesmos dados em memória, para conferir a contagem.</summary>
    private PunchService History() => new(
        _punches.Object,
        _members.Object,
        _schedules.Object,
        _companies.Object,
        new Mock<IUserRepository<User>>().Object,
        new Mock<INsrAllocator>().Object,
        new Mock<IUnitOfWork>().Object,
        _accessPolicy,
        new ScheduleResolver(),
        _companyClock,
        _clock.Object,
        new OfflinePunchBatchInfoValidator(),
        new ManualPunchInsertInfoValidator(),
        new Mock<ISubscriptionService>().Object,
        NullLogger<PunchService>.Instance,
        _justifications,
        _holidays.CreateLoader(_teams.Object, _companyClock));

    private static DateRangeQuery WindowQuery()
    {
        var window = DayIssueClassifier.Window(TODAY);
        return new DateRangeQuery { Start = window.Start.ToString("yyyy-MM-dd"), End = window.End.ToString("yyyy-MM-dd") };
    }

    [Fact]
    public async Task GetCollaboratorsAsync_ShouldCountPendingDaysInWindow_ExcludingToday()
    {
        // Bia ativa desde domingo (22/11): na janela restam seg 23 e ter 24, ambos sem marcação; hoje não conta.
        _memberStore.Single(m => m.MemberId == BIA).ActiveSince = TODAY.AddDays(-3);

        var bia = (await _sut.GetCollaboratorsAsync(COMPANY, ANA_USER, SUPORTE)).Single(c => c.MemberId == BIA);

        bia.PendingDays.Should().Be(2);
        bia.DaySituation.Should().Be(DaySituations.MISSING, "a situação de hoje não muda");
    }

    [Fact]
    public async Task GetCollaboratorsAsync_ShouldCountIncompleteAndPendingDays_OncePerDay()
    {
        var bia = _memberStore.Single(m => m.MemberId == BIA);
        bia.ActiveSince = TODAY.AddDays(-3);
        foreach (var time in new[] { "08:00", "12:00", "13:00" })
            AddPunch(BIA, TODAY.AddDays(-2), time);                 // seg: 3 válidas → incompleto
        foreach (var time in new[] { "08:00", "12:00", "13:00" })
            AddPunch(BIA, TODAY.AddDays(-1), time);
        AddPunch(BIA, TODAY.AddDays(-1), "17:00", PunchStatus.Pending); // ter: pendente (conta uma vez)

        var status = (await _sut.GetCollaboratorsAsync(COMPANY, ANA_USER, SUPORTE)).Single(c => c.MemberId == BIA);

        status.PendingDays.Should().Be(2);
        status.PendingPunches.Should().Be(1);
    }

    // ---------- Feriados (014) ----------

    [Fact]
    public async Task GetCollaboratorsAsync_ShouldReportDayOffAndNotCountMissing_WhenTodayIsHoliday()
    {
        _holidays.AddCompanyHoliday(COMPANY, TODAY, "Feriado da empresa");

        var bia = (await _sut.GetCollaboratorsAsync(COMPANY, ANA_USER, SUPORTE)).Single(c => c.MemberId == BIA);
        bia.DaySituation.Should().Be(DaySituations.DAY_OFF, "feriado sem marcação não é missing");

        var overview = await _sut.GetOverviewAsync(COMPANY, ANA_USER);
        overview.Should().OnlyContain(o => o.MissingToday == 0);
    }

    [Fact]
    public async Task GetCollaboratorsAsync_ShouldApplyTeamHoliday_OnlyToThatTeam()
    {
        foreach (var link in _teams.Collaborators)
            link.AddedAt = NOW.AddDays(-30);
        _holidays.AddTeamHoliday(COMPANY, TODAY, "Recesso do Suporte", SUPORTE);

        var bia = (await _sut.GetCollaboratorsAsync(COMPANY, ANA_USER, SUPORTE)).Single(c => c.MemberId == BIA);
        bia.DaySituation.Should().Be(DaySituations.DAY_OFF);

        var beto = (await _sut.GetUnassignedAsync(COMPANY, ANA_USER)).Single(c => c.Name == "Beto Dias");
        beto.DaySituation.Should().Be(DaySituations.MISSING, "sem equipe não recebe feriado de equipe");
    }

    [Fact]
    public async Task GetCollaboratorsAsync_ShouldNotCountHolidayInPendingDays()
    {
        _memberStore.Single(m => m.MemberId == BIA).ActiveSince = TODAY.AddDays(-3);
        _holidays.AddCompanyHoliday(COMPANY, TODAY.AddDays(-2), "Feriado");

        var bia = (await _sut.GetCollaboratorsAsync(COMPANY, ANA_USER, SUPORTE)).Single(c => c.MemberId == BIA);

        bia.PendingDays.Should().Be(1, "segunda é feriado; só a terça fica sem marcação");
    }

    [Fact]
    public async Task GetCollaboratorsAsync_ShouldNotCountDay_WhenPastDayIsComplete()
    {
        _memberStore.Single(m => m.MemberId == BIA).ActiveSince = TODAY.AddDays(-3);
        foreach (var time in new[] { "08:00", "12:00", "13:00", "17:00" })
            AddPunch(BIA, TODAY.AddDays(-1), time);

        var bia = (await _sut.GetCollaboratorsAsync(COMPANY, ANA_USER, SUPORTE)).Single(c => c.MemberId == BIA);

        bia.PendingDays.Should().Be(1, "só a segunda continua sem marcação");
    }

    [Fact]
    public async Task GetCollaboratorsAsync_ShouldNotCountPendingPunchOfToday_InPendingDays()
    {
        _memberStore.Single(m => m.MemberId == DUDA).ActiveSince = TODAY;
        AddPunch(DUDA, TODAY, "12:00", PunchStatus.Pending);

        var duda = (await _sut.GetCollaboratorsAsync(COMPANY, ANA_USER, SUPORTE)).Single(c => c.MemberId == DUDA);

        duda.PendingDays.Should().Be(0, "a janela termina ontem");
        duda.PendingPunches.Should().Be(1);
    }

    [Fact]
    public async Task GetCollaboratorsAsync_ShouldReportZeroPendingDays_WhenMemberHasNoWorkDays()
    {
        var zeca = (await _sut.GetCollaboratorsAsync(COMPANY, ANA_USER, VENDAS)).Single(c => c.MemberId == ZECA);

        zeca.PendingDays.Should().Be(0, "sem jornada não há dia útil nem marcação");
    }

    [Theory]
    [InlineData(SUPORTE)]
    [InlineData(VENDAS)]
    public async Task GetCollaboratorsAsync_ShouldMatchIssuesFilterOfHistory_ForEveryCollaborator(long teamId)
    {
        // Variedade na janela: Bia com dias incompletos/completos/pendentes, Caio com pendente de ontem, demais sem marcação.
        foreach (var time in new[] { "08:00", "12:00", "13:00" })
            AddPunch(BIA, TODAY.AddDays(-6), time);
        foreach (var time in new[] { "08:00", "12:00", "13:00", "17:00" })
            AddPunch(BIA, TODAY.AddDays(-7), time);
        AddPunch(BIA, TODAY.AddDays(-8), "08:00", PunchStatus.Pending);
        AddPunch(BIA, TODAY.AddDays(-40), "08:00", PunchStatus.Pending); // fora da janela

        var list = await _sut.GetCollaboratorsAsync(COMPANY, ANA_USER, teamId);

        list.Should().NotBeEmpty();
        foreach (var status in list)
        {
            var issues = await History().GetDaysAsync(COMPANY, ANA_USER, status.MemberId, WindowQuery(), DayFilters.ISSUES);
            status.PendingDays.Should().Be(issues.Count, $"pendingDays de {status.Name} = histórico com filter=issues");
        }
        list.Should().Contain(c => c.PendingDays > 0);
    }

    [Fact]
    public async Task GetUnassignedAsync_ShouldFillPendingDays()
    {
        _memberStore.Single(m => m.MemberId == BETO).ActiveSince = TODAY.AddDays(-3);

        var beto = (await _sut.GetUnassignedAsync(COMPANY, ANA_USER)).Single(c => c.MemberId == BETO);

        beto.PendingDays.Should().Be(2);
    }

    // ---------- Justificativa de dia (012) ----------

    private DayJustification Justify(long memberId, DateOnly date, bool approved) =>
        _justifications.Add(DayJustification.Create(COMPANY, memberId, date, JustificationType.Medical, null, ANA, approved, NOW));

    [Fact]
    public async Task GetCollaboratorsAsync_ShouldNotCountJustifiedDay_InPendingDays()
    {
        _memberStore.Single(m => m.MemberId == BIA).ActiveSince = TODAY.AddDays(-3);
        Justify(BIA, TODAY.AddDays(-2), approved: true);

        var bia = (await _sut.GetCollaboratorsAsync(COMPANY, ANA_USER, SUPORTE)).Single(c => c.MemberId == BIA);

        bia.PendingDays.Should().Be(1, "a segunda foi abonada; só a terça continua sem marcação");
        var issues = await History().GetDaysAsync(COMPANY, ANA_USER, BIA, WindowQuery(), DayFilters.ISSUES);
        issues.Select(d => d.Date).Should().Equal(TODAY.AddDays(-1));
    }

    [Fact]
    public async Task GetCollaboratorsAsync_ShouldCountPendingJustification_OncePerDay()
    {
        _memberStore.Single(m => m.MemberId == BIA).ActiveSince = TODAY.AddDays(-3);
        Justify(BIA, TODAY.AddDays(-2), approved: false);

        var bia = (await _sut.GetCollaboratorsAsync(COMPANY, ANA_USER, SUPORTE)).Single(c => c.MemberId == BIA);

        bia.PendingDays.Should().Be(2, "o pedido aguardando mantém o dia com pendência");
        var issues = await History().GetDaysAsync(COMPANY, ANA_USER, BIA, WindowQuery(), DayFilters.ISSUES);
        issues.Single(d => d.Date == TODAY.AddDays(-2)).Issue.Should().Be(DayIssues.PENDING);
    }

    [Fact]
    public async Task GetCollaboratorsAsync_ShouldShowDayOffToday_WhenTodayIsJustifiedWithoutPunches()
    {
        Justify(BIA, TODAY, approved: true);

        var status = (await _sut.GetCollaboratorsAsync(COMPANY, ANA_USER, SUPORTE)).Single(c => c.MemberId == BIA);

        status.DaySituation.Should().Be(DaySituations.DAY_OFF);
        (await _sut.GetOverviewAsync(COMPANY, ANA_USER)).Single(t => t.TeamId == SUPORTE).MissingToday.Should().Be(0);
    }

    [Fact]
    public async Task GetCollaboratorsAsync_ShouldLoadJustificationsInOneQuery()
    {
        await _sut.GetCollaboratorsAsync(COMPANY, ANA_USER, SUPORTE);

        _justifications.ListActiveCalls.Should().Be(1);
    }
}
