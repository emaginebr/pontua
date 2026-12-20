using Pontua.Domain.Enums;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;

namespace Pontua.Domain.Services;

/// <summary>
/// Resolução de jornada para (membro, data D) — R-08, com cargo sem ponto (R-01 da 003):
/// <list type="number">
/// <item>cargo do membro em D (<c>member_positions</c>) → versão do cargo mais recente com <c>effective_from ≤ D</c>;
/// se ela não registra ponto, o dia é <b>sem ponto</b> e a jornada própria é ignorada (o cargo manda);</item>
/// <item>senão, versão do membro mais recente com <c>effective_from ≤ D</c>, se existir e não herdar o cargo;</item>
/// <item>senão, a versão do cargo.</item>
/// </list>
/// </summary>
public class ScheduleResolver : IScheduleResolver
{
    public ResolvedSchedule? Resolve(
        long memberId,
        DateOnly date,
        IEnumerable<MemberPosition> memberPositions,
        IEnumerable<Schedule> schedules,
        HolidayCalendar? holidays = null)
    {
        var index = new VersionIndex(memberPositions, schedules);
        return ApplyHoliday(index.Resolve(memberId, date), memberId, date, holidays);
    }

    public IReadOnlyDictionary<long, IReadOnlyDictionary<DateOnly, ResolvedSchedule?>> ResolveRange(
        IEnumerable<long> memberIds,
        DateOnly start,
        DateOnly end,
        IEnumerable<MemberPosition> memberPositions,
        IEnumerable<Schedule> schedules,
        HolidayCalendar? holidays = null)
    {
        if (end < start)
            throw new ArgumentException("A data final deve ser maior ou igual à inicial.", nameof(end));

        var index = new VersionIndex(memberPositions, schedules);
        var result = new Dictionary<long, IReadOnlyDictionary<DateOnly, ResolvedSchedule?>>();
        foreach (var memberId in memberIds.Distinct())
        {
            var days = new Dictionary<DateOnly, ResolvedSchedule?>();
            for (var day = start; day <= end; day = day.AddDays(1))
                days[day] = ApplyHoliday(index.Resolve(memberId, day), memberId, day, holidays);
            result[memberId] = days;
        }
        return result;
    }

    /// <summary>
    /// Feriado (014, R-01): só em jornada de cargo que registra ponto — sem jornada ou cargo sem ponto, o dia já não é
    /// útil e continua igual. Vale também em dia de folga pela jornada (carga 0), só para exibir o nome.
    /// </summary>
    private static ResolvedSchedule? ApplyHoliday(ResolvedSchedule? schedule, long memberId, DateOnly date, HolidayCalendar? holidays)
    {
        if (schedule is not { RecordsPunches: true } || holidays == null || holidays.IsEmpty)
            return schedule;
        var holiday = holidays.For(memberId, date);
        return holiday == null ? schedule : schedule.WithHoliday(holiday);
    }

    /// <summary>Versões agrupadas por dono e ordenadas por vigência decrescente, para busca rápida por data.</summary>
    private sealed class VersionIndex
    {
        private readonly Dictionary<long, List<MemberPosition>> _positionsByMember;
        private readonly Dictionary<long, List<Schedule>> _schedulesByMember;
        private readonly Dictionary<long, List<Schedule>> _schedulesByPosition;

        public VersionIndex(IEnumerable<MemberPosition> memberPositions, IEnumerable<Schedule> schedules)
        {
            _positionsByMember = memberPositions
                .GroupBy(mp => mp.MemberId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(mp => mp.EffectiveFrom).ToList());

            var all = schedules.ToList();
            _schedulesByMember = all
                .Where(s => s.MemberId.HasValue)
                .GroupBy(s => s.MemberId!.Value)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.EffectiveFrom).ToList());
            _schedulesByPosition = all
                .Where(s => s.PositionId.HasValue)
                .GroupBy(s => s.PositionId!.Value)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.EffectiveFrom).ToList());
        }

        public ResolvedSchedule? Resolve(long memberId, DateOnly date)
        {
            var positionId = Latest(_positionsByMember, memberId, date, mp => mp.EffectiveFrom)?.PositionId;
            var positionSchedule = positionId == null
                ? null
                : Latest(_schedulesByPosition, positionId.Value, date, s => s.EffectiveFrom);

            // Cargo sem ponto (R-01): prevalece sobre a jornada própria do membro.
            if (positionSchedule is { RecordsPunches: false })
                return Build(positionSchedule, date, positionId, isMemberSchedule: false);

            var own = Latest(_schedulesByMember, memberId, date, s => s.EffectiveFrom);
            if (own != null && !own.InheritsPosition)
                return Build(own, date, positionId, isMemberSchedule: true);

            return positionSchedule == null ? null : Build(positionSchedule, date, positionId, isMemberSchedule: false);
        }

        private static T? Latest<T>(Dictionary<long, List<T>> source, long key, DateOnly date, Func<T, DateOnly> effectiveFrom)
            where T : class
        {
            if (!source.TryGetValue(key, out var versions))
                return null;
            // Lista em ordem decrescente: a primeira com effective_from ≤ D é a vigente.
            return versions.FirstOrDefault(v => effectiveFrom(v) <= date);
        }
    }

    private static ResolvedSchedule Build(Schedule schedule, DateOnly date, long? positionId, bool isMemberSchedule)
    {
        var dayOfWeek = date.DayOfWeek;
        // Versão sem ponto não tem dias; a guarda garante "não útil" mesmo se houver dados antigos.
        var scheduleDay = schedule.RecordsPunches ? schedule.Days.FirstOrDefault(d => d.DayOfWeek == dayOfWeek) : null;
        var isWorkDay = scheduleDay != null;

        IReadOnlyList<ResolvedPeriod> periods = Array.Empty<ResolvedPeriod>();
        if (isWorkDay)
        {
            periods = schedule.Periods
                .Where(p => schedule.Mode == ScheduleMode.Weekly ? p.DayOfWeek == null : p.DayOfWeek == dayOfWeek)
                .OrderBy(p => p.Sequence)
                .Select(p => new ResolvedPeriod(p.Sequence, p.Name, p.ExpectedTime))
                .ToList();
        }

        return new ResolvedSchedule
        {
            Date = date,
            ScheduleId = schedule.ScheduleId,
            PositionId = positionId,
            IsMemberSchedule = isMemberSchedule,
            Mode = schedule.Mode,
            RecordsPunches = schedule.RecordsPunches,
            IsWorkDay = isWorkDay,
            DailyMinutes = scheduleDay?.DailyMinutes ?? 0,
            WeeklyMinutes = schedule.WeeklyMinutes,
            Periods = periods
        };
    }
}
