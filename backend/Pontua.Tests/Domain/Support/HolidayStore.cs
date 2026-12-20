using Moq;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Tests.Domain.Support;

/// <summary>Carregador de feriados sem nenhum feriado (testes anteriores à 014).</summary>
public sealed class NoHolidays : IHolidayCalendarLoader
{
    public static readonly IHolidayCalendarLoader Loader = new NoHolidays();

    public Task<HolidayCalendar> LoadAsync(long companyId, string timeZoneId, IReadOnlyCollection<long> memberIds, DateOnly start, DateOnly end) =>
        Task.FromResult(HolidayCalendar.Empty);
}

/// <summary>
/// <see cref="IHolidayRepository{THoliday}"/> e <see cref="IRegionRepository{TRegion}"/> em memória (014), com os
/// índices únicos simulados (duplicado → <see cref="UniqueConstraintViolationException"/>). <see cref="CreateLoader"/>
/// monta o <see cref="HolidayCalendarLoader"/> real sobre o repositório de equipes informado.
/// </summary>
public sealed class HolidayStore
{
    private long _nextHolidayId = 1000;
    private long _nextRegionId = 500;

    public List<Holiday> Holidays { get; } = new();
    public List<Region> Regions { get; } = new();
    public Mock<IHolidayRepository<Holiday>> HolidayMock { get; } = new();
    public Mock<IRegionRepository<Region>> RegionMock { get; } = new();

    /// <summary>Teams cadastradas (para a contagem de uso das regiões).</summary>
    public Func<IEnumerable<Team>> Teams { get; set; } = () => Array.Empty<Team>();

    /// <summary>Quantas vezes a listagem de feriados foi consultada (checagem de N+1).</summary>
    public int ListCalls { get; private set; }

    public HolidayStore()
    {
        HolidayMock.Setup(r => r.GetByIdAsync(It.IsAny<long>(), It.IsAny<long>()))
            .ReturnsAsync((long companyId, long id) => Holidays.FirstOrDefault(h => h.CompanyId == companyId && h.HolidayId == id));
        HolidayMock.Setup(r => r.ListByCompanyAsync(It.IsAny<long>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<bool>()))
            .ReturnsAsync((long companyId, DateOnly start, DateOnly end, bool _) =>
            {
                ListCalls++;
                return Holidays.Where(h => h.CompanyId == companyId && h.Date >= start && h.Date <= end)
                    .OrderBy(h => h.Date).ThenBy(h => h.Scope).ThenBy(h => h.Name).ToList();
            });
        HolidayMock.Setup(r => r.InsertAsync(It.IsAny<Holiday>()))
            .ReturnsAsync((Holiday h) => { Insert(h); return h; });
        HolidayMock.Setup(r => r.InsertManyAsync(It.IsAny<IEnumerable<Holiday>>()))
            .Returns((IEnumerable<Holiday> list) =>
            {
                var items = list.ToList();
                if (items.Any(IsDuplicate) || items.GroupBy(Key).Any(g => g.Count() > 1))
                    throw new UniqueConstraintViolationException("ix_holidays_company_date");
                items.ForEach(Insert);
                return Task.CompletedTask;
            });
        HolidayMock.Setup(r => r.UpdateAsync(It.IsAny<Holiday>())).ReturnsAsync((Holiday h) => h);
        HolidayMock.Setup(r => r.DeleteAsync(It.IsAny<Holiday>()))
            .Returns((Holiday h) => { Holidays.Remove(h); return Task.CompletedTask; });

        RegionMock.Setup(r => r.GetByIdAsync(It.IsAny<long>(), It.IsAny<long>()))
            .ReturnsAsync((long companyId, long id) => Regions.FirstOrDefault(r => r.CompanyId == companyId && r.RegionId == id));
        RegionMock.Setup(r => r.ListByCompanyAsync(It.IsAny<long>()))
            .ReturnsAsync((long companyId) => Regions.Where(r => r.CompanyId == companyId).OrderBy(r => r.Name).ToList());
        RegionMock.Setup(r => r.ListByIdsAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((IEnumerable<long> ids) => Regions.Where(r => ids.Contains(r.RegionId)).ToList());
        RegionMock.Setup(r => r.ExistsNameAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<long?>()))
            .ReturnsAsync((long companyId, string name, long? except) => Regions.Any(r =>
                r.CompanyId == companyId && string.Equals(r.Name, name.Trim(), StringComparison.OrdinalIgnoreCase) && r.RegionId != except));
        RegionMock.Setup(r => r.CountUsageAsync(It.IsAny<long>(), It.IsAny<long?>()))
            .ReturnsAsync((long companyId, long? regionId) => Regions
                .Where(r => r.CompanyId == companyId && (regionId == null || r.RegionId == regionId))
                .Select(r => (r.RegionId, Usage: new RegionUsage(
                    Teams().Count(t => t.CompanyId == companyId && !t.IsDeleted && t.RegionId == r.RegionId),
                    Holidays.Count(h => h.CompanyId == companyId && h.RegionId == r.RegionId))))
                .Where(x => x.Usage.InUse)
                .ToDictionary(x => x.RegionId, x => x.Usage));
        RegionMock.Setup(r => r.InsertAsync(It.IsAny<Region>()))
            .ReturnsAsync((Region region) => { region.RegionId = _nextRegionId++; Regions.Add(region); return region; });
        RegionMock.Setup(r => r.UpdateAsync(It.IsAny<Region>())).ReturnsAsync((Region region) => region);
        RegionMock.Setup(r => r.DeleteAsync(It.IsAny<Region>()))
            .Returns((Region region) => { Regions.Remove(region); return Task.CompletedTask; });
    }

    public IHolidayRepository<Holiday> HolidayRepository => HolidayMock.Object;
    public IRegionRepository<Region> RegionRepository => RegionMock.Object;

    public IHolidayCalendarLoader CreateLoader(ITeamRepository<Team, TeamMember, TeamManager> teams, ICompanyClock companyClock) =>
        new HolidayCalendarLoader(HolidayRepository, teams, companyClock);

    public Region AddRegion(long companyId, string name)
    {
        var region = new Region { RegionId = _nextRegionId++, CompanyId = companyId, Name = name };
        Regions.Add(region);
        return region;
    }

    public Holiday AddCompanyHoliday(long companyId, DateOnly date, string name, long createdBy = 1) =>
        Add(Holiday.Create(companyId, date, name, Pontua.Domain.Enums.HolidayScope.Company, null, null, createdBy, DateTime.UtcNow));

    public Holiday AddRegionHoliday(long companyId, DateOnly date, string name, long regionId, long createdBy = 1) =>
        Add(Holiday.Create(companyId, date, name, Pontua.Domain.Enums.HolidayScope.Region, regionId, null, createdBy, DateTime.UtcNow));

    public Holiday AddTeamHoliday(long companyId, DateOnly date, string name, long teamId, long createdBy = 1) =>
        Add(Holiday.Create(companyId, date, name, Pontua.Domain.Enums.HolidayScope.Team, null, teamId, createdBy, DateTime.UtcNow));

    private Holiday Add(Holiday holiday)
    {
        Insert(holiday);
        return holiday;
    }

    private void Insert(Holiday holiday)
    {
        if (IsDuplicate(holiday))
            throw new UniqueConstraintViolationException("ix_holidays_company_date");
        holiday.HolidayId = _nextHolidayId++;
        Holidays.Add(holiday);
    }

    private bool IsDuplicate(Holiday holiday) => Holidays.Any(h => Key(h) == Key(holiday));

    private static (long, DateOnly, Pontua.Domain.Enums.HolidayScope, long?, long?) Key(Holiday h) =>
        (h.CompanyId, h.Date, h.Scope, h.RegionId, h.TeamId);
}
