using FluentAssertions;
using Moq;
using Pontua.Domain.Enums;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.DTO.Punches;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Domain;

/// <summary>
/// Feriado na resolução da jornada e na avaliação do dia (014, T007; research R-01..R-03): o resolver devolve o dia
/// como não útil com o feriado e a carga diária preservada; a abrangência segue o vínculo de equipe na data (fuso da
/// empresa) e a região atual da equipe; o avaliador zera o previsto, abona a carga diária (sem dupla contagem com a
/// justificativa) e mantém só a pendência de marcação aguardando aprovação.
/// </summary>
public class HolidayResolutionTests
{
    private const long COMPANY = 3;
    private const long OTHER_COMPANY = 4;
    private const long ANA = 11;   // equipe Curitiba (região Sul)
    private const long BIA = 12;   // equipe Recife (sem região)
    private const long CAIO = 13;  // sem equipe
    private const long DUDA = 14;  // entrou na equipe Curitiba depois do feriado
    private const long EDU = 15;   // saiu da equipe Curitiba antes do feriado
    private const long POSITION = 40;
    private const long CURITIBA = 70;
    private const long RECIFE = 71;
    private const string SAO_PAULO = "America/Sao_Paulo";

    private static readonly DateOnly MONDAY = new(2026, 11, 16);
    private static readonly DateOnly WEDNESDAY = MONDAY.AddDays(2);
    private static readonly DateOnly SATURDAY = MONDAY.AddDays(5);
    private static readonly DateOnly SUNDAY = MONDAY.AddDays(6);
    private static readonly DateOnly NOV_1 = new(2026, 11, 1);
    private static readonly DateTime NOW = new(2026, 11, 25, 18, 0, 0, DateTimeKind.Utc);
    private static long _nsr;

    private readonly ScheduleResolver _resolver = new();
    private readonly HolidayStore _holidays = new();
    private readonly TeamStore _teams = new();
    private readonly CompanyClock _companyClock;
    private readonly long _sul;

    private readonly Schedule _schedule = new()
    {
        ScheduleId = 900,
        PositionId = POSITION,
        Mode = ScheduleMode.Weekly,
        WeeklyMinutes = 2400,
        EffectiveFrom = NOV_1,
        Days = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday }
            .Select(d => new ScheduleDay { DayOfWeek = d, DailyMinutes = 480 }).ToList(),
        Periods = new[] { "Entrada", "Pausa", "Retorno", "Saída" }
            .Select((n, i) => new SchedulePeriod { Sequence = i + 1, Name = n }).ToList()
    };

    public HolidayResolutionTests()
    {
        var clock = new Mock<IClock>();
        clock.Setup(c => c.UtcNow).Returns(NOW);
        _companyClock = new CompanyClock(clock.Object);

        _sul = _holidays.AddRegion(COMPANY, "Sul").RegionId;
        _teams.AddTeam(CURITIBA, COMPANY, "Curitiba").RegionId = _sul;
        _teams.AddTeam(RECIFE, COMPANY, "Recife");

        Link(CURITIBA, ANA, addedLocal: NOV_1);
        Link(RECIFE, BIA, addedLocal: NOV_1);
        Link(CURITIBA, DUDA, addedLocal: WEDNESDAY.AddDays(1));
        Link(CURITIBA, EDU, addedLocal: NOV_1, removedLocal: WEDNESDAY);
    }

    /// <summary>Vínculo com <c>added_at</c>/<c>removed_at</c> em UTC às 10:00 locais (13:00 UTC) das datas informadas.</summary>
    private void Link(long teamId, long memberId, DateOnly addedLocal, DateOnly? removedLocal = null)
    {
        var link = _teams.AddCollaborator(teamId, memberId);
        link.AddedAt = _companyClock.ToUtc(addedLocal, new TimeOnly(10, 0), SAO_PAULO);
        if (removedLocal != null)
            link.Remove(1, _companyClock.ToUtc(removedLocal.Value, new TimeOnly(10, 0), SAO_PAULO));
    }

    private IHolidayCalendarLoader Loader => _holidays.CreateLoader(_teams.Object, _companyClock);

    private Task<HolidayCalendar> CalendarAsync(params long[] members) =>
        Loader.LoadAsync(COMPANY, SAO_PAULO, members, MONDAY, SUNDAY);

    private static MemberPosition PositionOf(long memberId) => new() { MemberId = memberId, PositionId = POSITION, EffectiveFrom = NOV_1 };

    private ResolvedSchedule? Resolve(long memberId, DateOnly date, HolidayCalendar calendar) =>
        _resolver.Resolve(memberId, date, new[] { PositionOf(memberId) }, new[] { _schedule }, calendar);

    private static Punch At(DateOnly date, string time, PunchStatus status = PunchStatus.Valid) =>
        Punch.Create(
            companyId: COMPANY, memberId: ANA, nsr: Interlocked.Increment(ref _nsr), kind: PunchKind.Normal,
            punchedAtUtc: date.ToDateTime(TimeOnly.Parse(time), DateTimeKind.Utc), workDate: date,
            receivedAtUtc: date.ToDateTime(TimeOnly.Parse(time), DateTimeKind.Utc), status: status,
            pendingReason: status == PunchStatus.Pending ? PendingReason.OutsideWorkday : null, createdByUserId: 7);

    // ---------- Resolver ----------

    [Fact]
    public async Task Resolve_ShouldMakeDayNonWorkingAndKeepDailyMinutes_WhenCompanyHoliday()
    {
        var holiday = _holidays.AddCompanyHoliday(COMPANY, WEDNESDAY, "Feriado da empresa");

        var result = Resolve(CAIO, WEDNESDAY, await CalendarAsync(CAIO));

        result!.IsWorkDay.Should().BeFalse();
        result.RecordsPunches.Should().BeTrue();
        result.DailyMinutes.Should().Be(480, "a carga do dia é preservada para o abono semanal");
        result.WeeklyMinutes.Should().Be(2400);
        result.Periods.Should().BeEmpty();
        result.Holiday.Should().Be(new HolidayRef(holiday.HolidayId, "Feriado da empresa", HolidayScope.Company));
        Resolve(CAIO, MONDAY, await CalendarAsync(CAIO))!.Holiday.Should().BeNull("só a data do feriado muda");
    }

    [Fact]
    public async Task Resolve_ShouldIgnoreHolidaysOfOtherCompanies()
    {
        _holidays.AddCompanyHoliday(OTHER_COMPANY, WEDNESDAY, "Outra empresa");

        Resolve(ANA, WEDNESDAY, await CalendarAsync(ANA))!.IsWorkDay.Should().BeTrue();
    }

    [Fact]
    public async Task Resolve_ShouldKeepNullAndNoPunchSchedules_WhenHoliday()
    {
        _holidays.AddCompanyHoliday(COMPANY, WEDNESDAY, "Feriado");
        var calendar = await CalendarAsync(ANA);

        _resolver.Resolve(ANA, WEDNESDAY, Array.Empty<MemberPosition>(), Array.Empty<Schedule>(), calendar)
            .Should().BeNull("sem jornada continua sem jornada");

        var noPunch = new Schedule { ScheduleId = 901, PositionId = POSITION, RecordsPunches = false, EffectiveFrom = NOV_1 };
        var resolved = _resolver.Resolve(ANA, WEDNESDAY, new[] { PositionOf(ANA) }, new[] { noPunch }, calendar);
        resolved!.RecordsPunches.Should().BeFalse();
        resolved.Holiday.Should().BeNull("cargo sem ponto não é afetado");
    }

    [Fact]
    public async Task Resolve_ShouldApplyRegionHoliday_OnlyToMembersInTeamOfThatRegionOnTheDate()
    {
        _holidays.AddRegionHoliday(COMPANY, WEDNESDAY, "Feriado do Sul", _sul);
        var calendar = await CalendarAsync(ANA, BIA, CAIO, DUDA, EDU);

        Resolve(ANA, WEDNESDAY, calendar)!.Holiday!.Scope.Should().Be(HolidayScope.Region);
        Resolve(BIA, WEDNESDAY, calendar)!.Holiday.Should().BeNull("equipe sem região");
        Resolve(CAIO, WEDNESDAY, calendar)!.Holiday.Should().BeNull("sem equipe, só feriado da empresa vale");
        Resolve(DUDA, WEDNESDAY, calendar)!.Holiday.Should().BeNull("entrou na equipe depois do feriado");
        Resolve(EDU, WEDNESDAY, calendar)!.Holiday.Should().BeNull("saiu da equipe no dia do feriado");
        Resolve(EDU, WEDNESDAY.AddDays(-1), calendar)!.Holiday.Should().BeNull("o feriado é só na quarta");
    }

    [Fact]
    public async Task Resolve_ShouldApplyRegionHoliday_ToMemberWhoLeftTeamAfterTheDate()
    {
        var link = _teams.AddCollaborator(RECIFE, CAIO);
        link.AddedAt = _companyClock.ToUtc(NOV_1, new TimeOnly(9, 0), SAO_PAULO);
        _teams.Teams.Single(t => t.TeamId == RECIFE).RegionId = _sul;
        link.Remove(1, _companyClock.ToUtc(WEDNESDAY.AddDays(1), new TimeOnly(9, 0), SAO_PAULO));
        _holidays.AddRegionHoliday(COMPANY, WEDNESDAY, "Feriado do Sul", _sul);

        Resolve(CAIO, WEDNESDAY, await CalendarAsync(CAIO))!.Holiday.Should().NotBeNull("estava na equipe na data");
    }

    [Fact]
    public async Task Resolve_ShouldUseCompanyTimeZone_WhenLinkWasAddedLateAtNightLocal()
    {
        // 23:30 de terça em São Paulo = 02:30 UTC de quarta: o vínculo já vale na terça local.
        var link = _teams.AddCollaborator(CURITIBA, CAIO);
        link.AddedAt = _companyClock.ToUtc(WEDNESDAY.AddDays(-1), new TimeOnly(23, 30), SAO_PAULO);
        link.AddedAt.Date.Should().Be(WEDNESDAY.ToDateTime(TimeOnly.MinValue).Date);
        _holidays.AddTeamHoliday(COMPANY, WEDNESDAY.AddDays(-1), "Aniversário da equipe", CURITIBA);

        Resolve(CAIO, WEDNESDAY.AddDays(-1), await CalendarAsync(CAIO))!.Holiday.Should().NotBeNull();
    }

    [Fact]
    public async Task Resolve_ShouldApplyTeamHoliday_OnlyToThatTeam_AndNotWhenTeamIsDeleted()
    {
        _holidays.AddTeamHoliday(COMPANY, WEDNESDAY, "Recesso Recife", RECIFE);

        var calendar = await CalendarAsync(ANA, BIA);
        Resolve(BIA, WEDNESDAY, calendar)!.Holiday!.Name.Should().Be("Recesso Recife");
        Resolve(ANA, WEDNESDAY, calendar)!.Holiday.Should().BeNull();

        _teams.Teams.Single(t => t.TeamId == RECIFE).Delete(1, NOW);
        Resolve(BIA, WEDNESDAY, await CalendarAsync(BIA))!.Holiday.Should().BeNull("equipe excluída não dá feriado");
    }

    [Fact]
    public async Task Resolve_ShouldUseCurrentRegionOfTheTeam()
    {
        _holidays.AddRegionHoliday(COMPANY, WEDNESDAY, "Feriado do Sul", _sul);
        _teams.Teams.Single(t => t.TeamId == CURITIBA).RegionId = null;

        Resolve(ANA, WEDNESDAY, await CalendarAsync(ANA))!.Holiday.Should().BeNull();
    }

    [Fact]
    public async Task Resolve_ShouldPreferCompanyHoliday_WhenSeveralApply()
    {
        _holidays.AddTeamHoliday(COMPANY, WEDNESDAY, "Da equipe", CURITIBA);
        _holidays.AddRegionHoliday(COMPANY, WEDNESDAY, "Da região", _sul);
        _holidays.AddCompanyHoliday(COMPANY, WEDNESDAY, "Da empresa");

        Resolve(ANA, WEDNESDAY, await CalendarAsync(ANA))!.Holiday!.Name.Should().Be("Da empresa");
    }

    [Fact]
    public async Task Loader_ShouldNotQueryTeamLinks_WhenOnlyCompanyHolidays()
    {
        _holidays.AddCompanyHoliday(COMPANY, WEDNESDAY, "Feriado");

        await CalendarAsync(ANA, BIA);

        _teams.Mock.Verify(r => r.ListCollaboratorHistoryOfMembersAsync(
            It.IsAny<IEnumerable<long>>(), It.IsAny<DateTime>(), It.IsAny<DateTime>()), Times.Never);
        _holidays.ListCalls.Should().Be(1);
    }

    [Fact]
    public async Task ResolveRange_ShouldMarkHolidayForEachMember_InOneBatch()
    {
        _holidays.AddRegionHoliday(COMPANY, WEDNESDAY, "Feriado do Sul", _sul);
        var calendar = await CalendarAsync(ANA, BIA);

        var range = _resolver.ResolveRange(new[] { ANA, BIA }, MONDAY, SUNDAY,
            new[] { PositionOf(ANA), PositionOf(BIA) }, new[] { _schedule }, calendar);

        range[ANA][WEDNESDAY]!.Holiday.Should().NotBeNull();
        range[ANA][MONDAY]!.Holiday.Should().BeNull();
        range[BIA][WEDNESDAY]!.Holiday.Should().BeNull();
        _teams.Mock.Verify(r => r.ListCollaboratorHistoryOfMembersAsync(
            It.IsAny<IEnumerable<long>>(), It.IsAny<DateTime>(), It.IsAny<DateTime>()), Times.Once);
    }

    // ---------- Avaliador ----------

    private async Task<ResolvedSchedule> HolidayScheduleAsync(DateOnly date)
    {
        if (!_holidays.Holidays.Any(h => h.Date == date))
            _holidays.AddCompanyHoliday(COMPANY, date, "Feriado");
        return Resolve(ANA, date, await CalendarAsync(ANA))!;
    }

    [Fact]
    public async Task Evaluate_ShouldZeroExpectedAndAbateDailyLoad_WhenHolidayWithoutPunches()
    {
        var day = DayEvaluator.Evaluate(WEDNESDAY, await HolidayScheduleAsync(WEDNESDAY), Array.Empty<Punch>());

        day.IsWorkDay.Should().BeFalse();
        day.ExpectedMinutes.Should().Be(0);
        day.JustifiedMinutes.Should().Be(480);
        day.Missing.Should().BeFalse();
        day.Incomplete.Should().BeFalse();
        day.HasPending.Should().BeFalse();
        day.Holiday!.Name.Should().Be("Feriado");
        DayIssueClassifier.Classify(day, WEDNESDAY.AddDays(5)).Should().BeNull();
    }

    [Fact]
    public async Task Evaluate_ShouldNotAbate_WhenDayDoesNotCountYet()
    {
        var day = DayEvaluator.Evaluate(WEDNESDAY, await HolidayScheduleAsync(WEDNESDAY), Array.Empty<Punch>(), countsExpected: false);

        day.ExpectedMinutes.Should().Be(0);
        day.JustifiedMinutes.Should().Be(0);
    }

    [Fact]
    public async Task Evaluate_ShouldKeepWorkedMinutesWithoutIncomplete_WhenPunchesOnHoliday()
    {
        var day = DayEvaluator.Evaluate(WEDNESDAY, await HolidayScheduleAsync(WEDNESDAY),
            new[] { At(WEDNESDAY, "09:00"), At(WEDNESDAY, "11:00"), At(WEDNESDAY, "12:00") });

        day.WorkedMinutes.Should().Be(120);
        day.Incomplete.Should().BeFalse();
        day.ExpectedMinutes.Should().Be(0);
        day.BalanceMinutes.Should().Be(120);
    }

    [Fact]
    public async Task Evaluate_ShouldKeepPending_WhenPunchOnHolidayAwaitsApproval()
    {
        var day = DayEvaluator.Evaluate(WEDNESDAY, await HolidayScheduleAsync(WEDNESDAY), new[] { At(WEDNESDAY, "09:00", PunchStatus.Pending) });

        day.HasPending.Should().BeTrue();
        DayIssueClassifier.Classify(day, WEDNESDAY.AddDays(1)).Should().Be(DayIssues.PENDING);
    }

    [Fact]
    public async Task Evaluate_ShouldCountHolidayOnce_WhenThereIsAlsoAnApprovedJustification()
    {
        var justification = DayJustification.Create(COMPANY, ANA, WEDNESDAY, JustificationType.Medical, null, ANA, approved: true, NOW);

        var day = DayEvaluator.Evaluate(WEDNESDAY, await HolidayScheduleAsync(WEDNESDAY), Array.Empty<Punch>(), justification: justification);

        day.JustifiedMinutes.Should().Be(480, "o feriado e a justificativa não somam");
        day.ExpectedMinutes.Should().Be(0);
    }

    [Fact]
    public async Task Evaluate_ShouldNotAbate_WhenHolidayFallsOnRestDay()
    {
        var day = DayEvaluator.Evaluate(SATURDAY, await HolidayScheduleAsync(SATURDAY), Array.Empty<Punch>());

        day.Holiday.Should().NotBeNull();
        day.JustifiedMinutes.Should().Be(0);
        day.ExpectedMinutes.Should().Be(0);
    }

    [Fact]
    public async Task WeekSummary_ShouldHaveNoDiscount_WhenWeekHasHoliday()
    {
        _holidays.AddCompanyHoliday(COMPANY, WEDNESDAY, "Feriado");
        var calendar = await CalendarAsync(ANA);
        var days = Enumerable.Range(0, 7).Select(i => MONDAY.AddDays(i)).Select(date =>
        {
            var schedule = Resolve(ANA, date, calendar);
            var punches = schedule!.IsWorkDay
                ? new[] { At(date, "08:00"), At(date, "12:00"), At(date, "13:00"), At(date, "17:00") }
                : Array.Empty<Punch>();
            return DayEvaluator.Evaluate(date, schedule, punches);
        }).ToList();

        var week = WorkHoursCalculator.SummarizeWeeks(days, MONDAY, SUNDAY).Single();

        week.Partial.Should().BeFalse();
        week.WorkedMinutes.Should().Be(4 * 480);
        week.ExpectedMinutes.Should().Be(2400 - 480);
        week.BalanceMinutes.Should().Be(0, "SC-004: semana com feriado sem desconto");
    }

    [Fact]
    public async Task PunchMapper_ShouldExposeHolidayOnDayRecord()
    {
        var day = DayEvaluator.Evaluate(WEDNESDAY, await HolidayScheduleAsync(WEDNESDAY), Array.Empty<Punch>());

        var record = PunchMapper.ToDayRecord(day, SAO_PAULO, _companyClock, today: WEDNESDAY.AddDays(1));

        record.Holiday!.Name.Should().Be("Feriado");
        record.Holiday.Scope.Should().Be("company");
        record.IsWorkDay.Should().BeFalse();
        record.ExpectedMinutes.Should().Be(0);
        record.Issue.Should().BeNull();
    }
}
