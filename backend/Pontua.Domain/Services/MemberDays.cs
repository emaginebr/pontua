using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>
/// Avaliação dia a dia de um membro num intervalo (R-07, R-09): carrega em lote as versões de jornada e as
/// marcações (e as justificativas ativas, 012) e devolve uma <see cref="DayEvaluation"/> para <b>cada</b> dia do intervalo, inclusive sem marcações.
/// O predicado <c>countsExpected</c> (ver <see cref="MemberActivity.ExpectedCounts"/>) zera o previsto dos dias
/// futuros e dos dias em que o membro não estava ativo. Os feriados do membro no intervalo (014) vêm no mesmo lote.
/// </summary>
public static class MemberDays
{
    public static async Task<(IReadOnlyList<DayEvaluation> Days, IReadOnlyList<Punch> Punches)> EvaluateAsync(
        IMemberRepository<Member, MemberPosition> memberRepository,
        IScheduleRepository<Schedule> scheduleRepository,
        IPunchRepository<Punch, PunchStatusChange> punchRepository,
        IDayJustificationRepository<DayJustification> justificationRepository,
        IScheduleResolver scheduleResolver,
        IHolidayCalendarLoader holidayLoader,
        Company company,
        long memberId,
        DateRange range,
        Func<DateOnly, bool>? countsExpected = null)
    {
        var versions = await ScheduleVersions.LoadAsync(
            memberRepository, scheduleRepository, new[] { memberId }, HolidayWindow.For(holidayLoader, company, range));
        var punches = await punchRepository.ListByMemberAsync(memberId, range.Start, range.End);
        // Justificativas ativas do intervalo em uma consulta (012, R-02).
        var justifications = await justificationRepository.ListActiveAsync(company.CompanyId, range.Start, range.End, new[] { memberId });
        return (Evaluate(memberId, range, versions, punches, scheduleResolver, countsExpected, justifications), punches);
    }

    public static IReadOnlyList<DayEvaluation> Evaluate(
        long memberId,
        DateRange range,
        ScheduleVersions versions,
        IEnumerable<Punch> punches,
        IScheduleResolver scheduleResolver,
        Func<DateOnly, bool>? countsExpected = null,
        IEnumerable<DayJustification>? justifications = null)
    {
        var schedules = scheduleResolver.ResolveRange(
            new[] { memberId }, range.Start, range.End, versions.MemberPositions, versions.Schedules, versions.Holidays)[memberId];
        var byDate = punches
            .Where(p => p.MemberId == memberId && range.Contains(p.WorkDate))
            .GroupBy(p => p.WorkDate)
            .ToDictionary(g => g.Key, g => g.ToList());
        var justificationByDate = (justifications ?? Enumerable.Empty<DayJustification>())
            .Where(j => j.MemberId == memberId && j.IsActive && range.Contains(j.WorkDate))
            .GroupBy(j => j.WorkDate)
            .ToDictionary(g => g.Key, g => g.First());

        return range.Days()
            .Select(day => DayEvaluator.Evaluate(
                day,
                schedules.GetValueOrDefault(day),
                byDate.TryGetValue(day, out var dayPunches) ? dayPunches : new List<Punch>(),
                countsExpected?.Invoke(day) ?? true,
                justificationByDate.GetValueOrDefault(day)))
            .ToList();
    }

    /// <summary>
    /// Período calculado (R-07) de cada marcação informada, avaliando os dias delas com todas as marcações do membro
    /// (as informadas são acrescentadas se ainda não estiverem no banco).
    /// </summary>
    public static async Task<Dictionary<long, string?>> PeriodNamesAsync(
        IMemberRepository<Member, MemberPosition> memberRepository,
        IScheduleRepository<Schedule> scheduleRepository,
        IPunchRepository<Punch, PunchStatusChange> punchRepository,
        IScheduleResolver scheduleResolver,
        IHolidayCalendarLoader holidayLoader,
        Company company,
        long memberId,
        IReadOnlyCollection<Punch> punches)
    {
        var result = new Dictionary<long, string?>();
        if (punches.Count == 0)
            return result;

        var range = new DateRange(punches.Min(p => p.WorkDate), punches.Max(p => p.WorkDate));
        var versions = await ScheduleVersions.LoadAsync(
            memberRepository, scheduleRepository, new[] { memberId }, HolidayWindow.For(holidayLoader, company, range));
        var dayPunches = await punchRepository.ListByMemberAsync(memberId, range.Start, range.End);
        foreach (var punch in punches.Where(p => dayPunches.All(d => d.PunchId != p.PunchId)))
            dayPunches.Add(punch);

        var wanted = punches.Select(p => p.WorkDate).ToHashSet();
        foreach (var day in Evaluate(memberId, range, versions, dayPunches, scheduleResolver).Where(d => wanted.Contains(d.Date)))
        {
            foreach (var evaluated in day.Punches)
                result[evaluated.Punch.PunchId] = evaluated.Period?.Name;
        }
        return result;
    }
}
