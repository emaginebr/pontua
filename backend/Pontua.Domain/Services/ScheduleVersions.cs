using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>
/// Versões necessárias ao <see cref="Interfaces.IScheduleResolver"/> (R-08), carregadas em lote: histórico de
/// cargos dos membros, jornadas próprias dos membros e jornadas de todos os cargos que eles já tiveram — e, na 014,
/// o calendário de feriados (<see cref="Holidays"/>) do intervalo pedido em <see cref="HolidayWindow"/>.
/// </summary>
public sealed record ScheduleVersions(IReadOnlyList<MemberPosition> MemberPositions, IReadOnlyList<Schedule> Schedules)
{
    /// <summary>Feriados dos membros no intervalo carregado (vazio se nenhum intervalo foi pedido).</summary>
    public HolidayCalendar Holidays { get; init; } = HolidayCalendar.Empty;

    public static async Task<ScheduleVersions> LoadAsync(
        IMemberRepository<Member, MemberPosition> memberRepository,
        IScheduleRepository<Schedule> scheduleRepository,
        IEnumerable<long> memberIds,
        HolidayWindow? holidays = null)
    {
        var ids = memberIds.Distinct().ToList();
        if (ids.Count == 0)
            return new ScheduleVersions(Array.Empty<MemberPosition>(), Array.Empty<Schedule>());

        var memberPositions = await memberRepository.ListPositionHistoryAsync(ids);
        var schedules = new List<Schedule>(await scheduleRepository.ListByMembersAsync(ids));

        var positionIds = memberPositions.Select(mp => mp.PositionId).Distinct().ToList();
        if (positionIds.Count > 0)
            schedules.AddRange(await scheduleRepository.ListByPositionsAsync(positionIds));

        var calendar = holidays == null
            ? HolidayCalendar.Empty
            : await holidays.Loader.LoadAsync(holidays.CompanyId, holidays.TimeZoneId, ids, holidays.Start, holidays.End);

        return new ScheduleVersions(memberPositions, schedules) { Holidays = calendar };
    }
}

/// <summary>Intervalo (datas locais) e empresa cujos feriados o <see cref="ScheduleVersions.LoadAsync"/> carrega (014).</summary>
public sealed record HolidayWindow(IHolidayCalendarLoader Loader, long CompanyId, string TimeZoneId, DateOnly Start, DateOnly End)
{
    public static HolidayWindow For(IHolidayCalendarLoader loader, Company company, DateOnly start, DateOnly end) =>
        new(loader, company.CompanyId, company.TimeZone, start, end);

    public static HolidayWindow For(IHolidayCalendarLoader loader, Company company, DateRange range) =>
        new(loader, company.CompanyId, company.TimeZone, range.Start, range.End);
}
