using FluentAssertions;
using Pontua.Domain.Enums;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.DTO.Punches;

namespace Pontua.Tests.Domain;

/// <summary>
/// Efeito da justificativa no dia (012, research R-01): aprovada zera o previsto e tira <c>missing</c>/<c>incomplete</c>
/// sem mexer nas horas trabalhadas; aguardando vira <c>hasPending</c>; recusada/cancelada não tem efeito. O
/// <see cref="DayIssueClassifier"/> e o resumo de horas seguem a avaliação.
/// </summary>
public class DayEvaluatorJustificationTests
{
    private static readonly DateOnly MONDAY = new(2026, 11, 23);
    private static readonly DateOnly TODAY = MONDAY.AddDays(2);
    private static readonly DateTime NOW = new(2026, 11, 25, 18, 0, 0, DateTimeKind.Utc);
    private const long MEMBER = 15;
    private static long _nsr;

    private static ResolvedSchedule WorkDay(DateOnly date, int dailyMinutes = 480, int weeklyMinutes = 2400) => new()
    {
        Date = date,
        ScheduleId = 1,
        Mode = ScheduleMode.Weekly,
        IsWorkDay = true,
        DailyMinutes = dailyMinutes,
        WeeklyMinutes = weeklyMinutes,
        Periods = new[]
        {
            new ResolvedPeriod(1, "Entrada", new TimeOnly(8, 0)),
            new ResolvedPeriod(2, "Pausa", new TimeOnly(12, 0)),
            new ResolvedPeriod(3, "Retorno", new TimeOnly(13, 0)),
            new ResolvedPeriod(4, "Saída", new TimeOnly(17, 0))
        }
    };

    private static ResolvedSchedule RestDay(DateOnly date, int weeklyMinutes = 2400) => new()
    {
        Date = date, ScheduleId = 1, Mode = ScheduleMode.Weekly, IsWorkDay = false, DailyMinutes = 0, WeeklyMinutes = weeklyMinutes
    };

    private static Punch At(DateOnly date, string time, PunchStatus status = PunchStatus.Valid) =>
        Punch.Create(
            companyId: 1,
            memberId: MEMBER,
            nsr: Interlocked.Increment(ref _nsr),
            kind: PunchKind.Normal,
            punchedAtUtc: date.ToDateTime(TimeOnly.Parse(time), DateTimeKind.Utc),
            workDate: date,
            receivedAtUtc: date.ToDateTime(TimeOnly.Parse(time), DateTimeKind.Utc),
            status: status,
            pendingReason: status == PunchStatus.Pending ? PendingReason.OutsideWorkday : null,
            createdByUserId: 7);

    private static DayJustification Justification(DateOnly date, JustificationStatus status)
    {
        var justification = DayJustification.Create(1, MEMBER, date, JustificationType.Medical, null, MEMBER,
            approved: status == JustificationStatus.Approved, NOW);
        if (status == JustificationStatus.Rejected)
            justification.Reject(12, "não", NOW);
        if (status == JustificationStatus.Cancelled)
            justification.Cancel(MEMBER, NOW);
        return justification;
    }

    [Fact]
    public void Evaluate_ShouldZeroExpectedAndClearMissing_WhenApprovedJustificationOnDayWithoutPunches()
    {
        var day = DayEvaluator.Evaluate(MONDAY, WorkDay(MONDAY), Array.Empty<Punch>(),
            justification: Justification(MONDAY, JustificationStatus.Approved));

        day.ExpectedMinutes.Should().Be(0);
        day.JustifiedMinutes.Should().Be(480);
        day.Missing.Should().BeFalse();
        day.Incomplete.Should().BeFalse();
        day.HasPending.Should().BeFalse();
        day.IsWorkDay.Should().BeTrue("a jornada não muda: o dia continua sendo de trabalho");
        day.BalanceMinutes.Should().Be(0);
        day.IsJustified.Should().BeTrue();
        DayIssueClassifier.Classify(day, TODAY).Should().BeNull();
    }

    [Fact]
    public void Evaluate_ShouldKeepWorkedMinutesAndClearIncomplete_WhenApprovedJustificationOnDayWithPunches()
    {
        // Saiu cedo para o médico: 08:00–12:00 e 13:00 sem saída.
        var punches = new[] { At(MONDAY, "08:00"), At(MONDAY, "12:00"), At(MONDAY, "13:00") };

        var day = DayEvaluator.Evaluate(MONDAY, WorkDay(MONDAY), punches,
            justification: Justification(MONDAY, JustificationStatus.Approved));

        day.WorkedMinutes.Should().Be(240);
        day.ExpectedMinutes.Should().Be(0);
        day.Incomplete.Should().BeFalse();
        day.BalanceMinutes.Should().Be(240, "as horas registradas continuam somando");
        DayIssueClassifier.Classify(day, TODAY).Should().BeNull();
    }

    [Fact]
    public void Evaluate_ShouldMarkPending_WhenJustificationAwaitsApproval()
    {
        var day = DayEvaluator.Evaluate(MONDAY, WorkDay(MONDAY), Array.Empty<Punch>(),
            justification: Justification(MONDAY, JustificationStatus.Pending));

        day.HasPending.Should().BeTrue();
        day.ExpectedMinutes.Should().Be(480, "aguardando ainda não abona");
        day.Missing.Should().BeTrue();
        DayIssueClassifier.Classify(day, TODAY).Should().Be(DayIssues.PENDING);
    }

    [Theory]
    [InlineData(JustificationStatus.Rejected)]
    [InlineData(JustificationStatus.Cancelled)]
    public void Evaluate_ShouldIgnoreJustification_WhenRejectedOrCancelled(JustificationStatus status)
    {
        var day = DayEvaluator.Evaluate(MONDAY, WorkDay(MONDAY), Array.Empty<Punch>(), justification: Justification(MONDAY, status));

        day.Justification.Should().BeNull();
        day.Missing.Should().BeTrue();
        day.ExpectedMinutes.Should().Be(480);
        DayIssueClassifier.Classify(day, TODAY).Should().Be(DayIssues.MISSING);
    }

    [Fact]
    public void Evaluate_ShouldIgnoreJustification_WhenItIsForAnotherDay()
    {
        var day = DayEvaluator.Evaluate(MONDAY, WorkDay(MONDAY), Array.Empty<Punch>(),
            justification: Justification(MONDAY.AddDays(1), JustificationStatus.Approved));

        day.Missing.Should().BeTrue();
        day.Justification.Should().BeNull();
    }

    [Fact]
    public void Summarize_ShouldNotDiscountJustifiedDay_WhenWholeWeekUsesWeeklyLoad()
    {
        // Semana de 23/11 a 29/11, toda passada: seg justificada (médica), ter–sex completos (8 h).
        var start = MONDAY;
        var end = MONDAY.AddDays(6);
        var days = new List<DayEvaluation>();
        var punches = new List<Punch>();
        for (var date = start; date <= end; date = date.AddDays(1))
        {
            var isWorkDay = date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
            var dayPunches = isWorkDay && date != MONDAY
                ? new[] { At(date, "08:00"), At(date, "12:00"), At(date, "13:00"), At(date, "17:00") }
                : Array.Empty<Punch>();
            punches.AddRange(dayPunches);
            days.Add(DayEvaluator.Evaluate(date, isWorkDay ? WorkDay(date) : RestDay(date), dayPunches,
                justification: date == MONDAY ? Justification(MONDAY, JustificationStatus.Approved) : null));
        }

        var summary = SummaryService.Summarize(new DateRange(start, end), days, punches);

        summary.Weeks.Should().ContainSingle().Which.ExpectedMinutes.Should().Be(2400 - 480);
        summary.Totals.ExpectedMinutes.Should().Be(4 * 480);
        summary.Totals.WorkedMinutes.Should().Be(4 * 480);
        summary.Totals.BalanceMinutes.Should().Be(0, "o dia justificado não desconta do saldo");
    }

    [Fact]
    public void Summarize_ShouldNotDiscountJustifiedDay_WhenPartialWeekUsesDailySum()
    {
        var start = MONDAY;
        var end = MONDAY.AddDays(1);
        var days = new List<DayEvaluation>
        {
            DayEvaluator.Evaluate(MONDAY, WorkDay(MONDAY), Array.Empty<Punch>(),
                justification: Justification(MONDAY, JustificationStatus.Approved)),
            DayEvaluator.Evaluate(MONDAY.AddDays(1), WorkDay(MONDAY.AddDays(1)), Array.Empty<Punch>())
        };

        var summary = SummaryService.Summarize(new DateRange(start, end), days, Array.Empty<Punch>());

        summary.Totals.ExpectedMinutes.Should().Be(480, "só a terça (sem justificativa) é prevista");
        summary.Totals.BalanceMinutes.Should().Be(-480);
    }
}
