using FluentAssertions;
using Pontua.Domain.Enums;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.DTO.Punches;

namespace Pontua.Tests.Domain;

/// <summary>
/// Regra única de "dia com pendência" (011, research R-02/R-04): prioridade pending &gt; incomplete &gt; missing,
/// hoje só pode ser <c>pending</c> e a janela é <c>[hoje − 30, hoje − 1]</c>.
/// </summary>
public class DayIssueClassifierTests
{
    private static readonly DateOnly TODAY = new(2026, 11, 25);
    private static readonly DateOnly YESTERDAY = TODAY.AddDays(-1);

    private static DayEvaluation Day(
        DateOnly date, bool hasPending = false, bool incomplete = false, bool missing = false, bool countsExpected = true) => new()
    {
        Date = date,
        IsWorkDay = true,
        HasPending = hasPending,
        Incomplete = incomplete,
        Missing = missing,
        CountsExpected = countsExpected
    };

    [Fact]
    public void Classify_ShouldReturnNull_WhenPastDayHasNoIssue()
    {
        DayIssueClassifier.Classify(Day(YESTERDAY), TODAY).Should().BeNull();
    }

    [Fact]
    public void Classify_ShouldReturnPending_WhenDayHasPendingPunch_EvenIfIncomplete()
    {
        DayIssueClassifier.Classify(Day(YESTERDAY, hasPending: true, incomplete: true), TODAY)
            .Should().Be(DayIssues.PENDING, "pending tem prioridade sobre incomplete");
    }

    [Fact]
    public void Classify_ShouldReturnPending_WhenDayHasPendingPunch_EvenIfMissing()
    {
        DayIssueClassifier.Classify(Day(YESTERDAY, hasPending: true, missing: true), TODAY)
            .Should().Be(DayIssues.PENDING, "pending tem prioridade sobre missing");
    }

    [Fact]
    public void Classify_ShouldReturnIncomplete_WhenPastDayHasOddPunches()
    {
        DayIssueClassifier.Classify(Day(YESTERDAY, incomplete: true), TODAY).Should().Be(DayIssues.INCOMPLETE);
    }

    [Fact]
    public void Classify_ShouldPreferIncomplete_OverMissing()
    {
        DayIssueClassifier.Classify(Day(YESTERDAY, incomplete: true, missing: true), TODAY).Should().Be(DayIssues.INCOMPLETE);
    }

    [Fact]
    public void Classify_ShouldReturnMissing_WhenPastWorkDayHasNoPunch()
    {
        DayIssueClassifier.Classify(Day(YESTERDAY, missing: true), TODAY).Should().Be(DayIssues.MISSING);
    }

    [Fact]
    public void Classify_ShouldReturnPending_ForTodayWithPendingPunch()
    {
        DayIssueClassifier.Classify(Day(TODAY, hasPending: true), TODAY).Should().Be(DayIssues.PENDING);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Classify_ShouldReturnNull_ForTodayIncompleteOrMissing(bool incomplete, bool missing)
    {
        DayIssueClassifier.Classify(Day(TODAY, incomplete: incomplete, missing: missing), TODAY)
            .Should().BeNull("o dia de hoje ainda está em curso");
    }

    [Fact]
    public void Classify_ShouldReturnNull_ForFutureDay()
    {
        DayIssueClassifier.Classify(Day(TODAY.AddDays(1), incomplete: true, missing: true), TODAY).Should().BeNull();
    }

    [Fact]
    public void Classify_ShouldNotReturnIncomplete_WhenMemberWasNotActive()
    {
        DayIssueClassifier.Classify(Day(YESTERDAY, incomplete: true, countsExpected: false), TODAY)
            .Should().BeNull("sem vínculo ativo o previsto não conta");
    }

    [Fact]
    public void Classify_ShouldNotReturnMissing_ForNonWorkDay()
    {
        var dayOff = new ResolvedSchedule
        {
            Date = YESTERDAY,
            ScheduleId = 1,
            Mode = ScheduleMode.Weekly,
            IsWorkDay = false,
            DailyMinutes = 0,
            WeeklyMinutes = 2400,
            Periods = Array.Empty<ResolvedPeriod>()
        };

        var evaluation = DayEvaluator.Evaluate(YESTERDAY, dayOff, Array.Empty<Punch>());

        evaluation.Missing.Should().BeFalse();
        DayIssueClassifier.Classify(evaluation, TODAY).Should().BeNull();
    }

    [Fact]
    public void Classify_ShouldReturnIncomplete_ForEvaluatedDayWithThreeValidPunches()
    {
        var workDay = new ResolvedSchedule
        {
            Date = YESTERDAY,
            ScheduleId = 1,
            Mode = ScheduleMode.Weekly,
            IsWorkDay = true,
            DailyMinutes = 480,
            WeeklyMinutes = 2400,
            Periods = new[]
            {
                new ResolvedPeriod(1, "Entrada", new TimeOnly(8, 0)),
                new ResolvedPeriod(2, "Pausa", new TimeOnly(12, 0)),
                new ResolvedPeriod(3, "Retorno", new TimeOnly(13, 0)),
                new ResolvedPeriod(4, "Saída", new TimeOnly(17, 0))
            }
        };
        var punches = new[] { "08:00", "12:00", "13:00" }
            .Select((time, i) => Punch.Create(1, 15, i + 1, PunchKind.Normal,
                YESTERDAY.ToDateTime(TimeOnly.Parse(time), DateTimeKind.Utc), YESTERDAY,
                YESTERDAY.ToDateTime(TimeOnly.Parse(time), DateTimeKind.Utc), PunchStatus.Valid, null, 7))
            .ToList();

        var evaluation = DayEvaluator.Evaluate(YESTERDAY, workDay, punches);

        DayIssueClassifier.Classify(evaluation, TODAY).Should().Be(DayIssues.INCOMPLETE);
    }

    [Fact]
    public void Window_ShouldCoverThirtyPastDays_EndingYesterday()
    {
        var window = DayIssueClassifier.Window(TODAY);

        window.Start.Should().Be(new DateOnly(2026, 10, 26));
        window.End.Should().Be(YESTERDAY);
        window.TotalDays.Should().Be(30);
        window.Contains(TODAY).Should().BeFalse();
    }
}
