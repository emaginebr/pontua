using Pontua.Domain.Enums;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <inheritdoc cref="IHolidayCalendarLoader"/>
public class HolidayCalendarLoader : IHolidayCalendarLoader
{
    private readonly IHolidayRepository<Holiday> _holidayRepository;
    private readonly ITeamRepository<Team, TeamMember, TeamManager> _teamRepository;
    private readonly ICompanyClock _companyClock;

    public HolidayCalendarLoader(
        IHolidayRepository<Holiday> holidayRepository,
        ITeamRepository<Team, TeamMember, TeamManager> teamRepository,
        ICompanyClock companyClock)
    {
        _holidayRepository = holidayRepository;
        _teamRepository = teamRepository;
        _companyClock = companyClock;
    }

    public async Task<HolidayCalendar> LoadAsync(
        long companyId, string timeZoneId, IReadOnlyCollection<long> memberIds, DateOnly start, DateOnly end)
    {
        if (end < start || memberIds.Count == 0)
            return HolidayCalendar.Empty;

        var holidays = await _holidayRepository.ListByCompanyAsync(companyId, start, end);
        if (holidays.Count == 0)
            return HolidayCalendar.Empty;
        if (holidays.All(h => h.Scope == HolidayScope.Company))
            return new HolidayCalendar(holidays, Array.Empty<TeamLinkPeriod>());

        // Vínculos que tocam o intervalo (R-03): added_at/removed_at são UTC — convertidos para o dia local da empresa.
        var (fromUtc, toUtc) = _companyClock.UtcBounds(start, end, timeZoneId);
        var links = await _teamRepository.ListCollaboratorHistoryOfMembersAsync(memberIds, fromUtc, toUtc);
        var periods = links
            .Where(l => l.Team is { DeletedAt: null })
            .Select(l => new TeamLinkPeriod(
                l.MemberId,
                l.TeamId,
                l.Team!.RegionId,
                _companyClock.LocalDate(l.AddedAt, timeZoneId),
                l.RemovedAt == null ? null : _companyClock.LocalDate(l.RemovedAt.Value, timeZoneId)))
            .ToList();
        return new HolidayCalendar(holidays, periods);
    }
}
