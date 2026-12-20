using FluentValidation;
using Microsoft.Extensions.Logging;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Validators;
using Pontua.DTO.Holidays;
using Pontua.Infra.Interfaces.Repository;
using ValidationException = Pontua.Domain.Exceptions.ValidationException;

namespace Pontua.Domain.Services;

/// <summary>
/// Feriados da empresa (014, FR-001..FR-005, FR-008, FR-009): cadastro por data e abrangência (empresa, região ou
/// equipe), renomear, excluir e importar os nacionais do ano. Só o responsável. O efeito nos dias vem da resolução
/// da jornada (<see cref="HolidayCalendarLoader"/>), sem nada gravado nos dias.
/// </summary>
public class HolidayService : IHolidayService
{
    public const string HOLIDAY_NOT_FOUND_MESSAGE = "Feriado não encontrado.";
    public const string DUPLICATE_MESSAGE = "Já existe um feriado nesta data com a mesma abrangência.";
    public const string REGION_NOT_FOUND_MESSAGE = "Região não encontrada nesta empresa.";
    public const string TEAM_NOT_FOUND_MESSAGE = "Equipe não encontrada nesta empresa.";
    public static readonly string YEAR_INVALID_MESSAGE =
        $"Informe um ano entre {BrazilNationalHolidays.MIN_YEAR} e {BrazilNationalHolidays.MAX_YEAR}.";

    private readonly IHolidayRepository<Holiday> _holidayRepository;
    private readonly IRegionRepository<Region> _regionRepository;
    private readonly ITeamRepository<Team, TeamMember, TeamManager> _teamRepository;
    private readonly ICompanyRepository<Company> _companyRepository;
    private readonly ICompanyAccessPolicy _accessPolicy;
    private readonly ICompanyClock _companyClock;
    private readonly IClock _clock;
    private readonly IValidator<HolidayInsertInfo> _insertValidator;
    private readonly IValidator<HolidayUpdateInfo> _updateValidator;
    private readonly ILogger<HolidayService> _logger;

    public HolidayService(
        IHolidayRepository<Holiday> holidayRepository,
        IRegionRepository<Region> regionRepository,
        ITeamRepository<Team, TeamMember, TeamManager> teamRepository,
        ICompanyRepository<Company> companyRepository,
        ICompanyAccessPolicy accessPolicy,
        ICompanyClock companyClock,
        IClock clock,
        IValidator<HolidayInsertInfo> insertValidator,
        IValidator<HolidayUpdateInfo> updateValidator,
        ILogger<HolidayService> logger)
    {
        _holidayRepository = holidayRepository;
        _regionRepository = regionRepository;
        _teamRepository = teamRepository;
        _companyRepository = companyRepository;
        _accessPolicy = accessPolicy;
        _companyClock = companyClock;
        _clock = clock;
        _insertValidator = insertValidator;
        _updateValidator = updateValidator;
        _logger = logger;
    }

    public async Task<List<HolidayInfo>> ListAsync(long companyId, long userId, int? year)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        var selected = await ResolveYearAsync(companyId, year);
        var holidays = await _holidayRepository.ListByCompanyAsync(
            companyId, new DateOnly(selected, 1, 1), new DateOnly(selected, 12, 31), includeTargets: true);
        return holidays.Select(ToInfo).ToList();
    }

    public async Task<HolidayInfo> CreateAsync(long companyId, long userId, HolidayInsertInfo info)
    {
        var access = await _accessPolicy.RequireOwnerAsync(companyId, userId);
        await _insertValidator.EnsureValidAsync(info);
        HolidayRules.TryParseScope(info.Scope, out var scope);

        // Região e equipe têm de ser da empresa (equipe não excluída): senão 400 no campo.
        Region? region = null;
        Team? team = null;
        if (scope == HolidayScope.Region)
        {
            region = await _regionRepository.GetByIdAsync(companyId, info.RegionId!.Value)
                ?? throw new ValidationException("regionId", REGION_NOT_FOUND_MESSAGE);
        }
        if (scope == HolidayScope.Team)
        {
            team = await _teamRepository.GetByIdAsync(companyId, info.TeamId!.Value)
                ?? throw new ValidationException("teamId", TEAM_NOT_FOUND_MESSAGE);
        }

        var date = info.Date!.Value;
        var holiday = Holiday.Create(
            companyId, date, info.Name, scope, region?.RegionId, team?.TeamId, access.MemberId!.Value, _clock.UtcNow);

        var sameDay = await _holidayRepository.ListByCompanyAsync(companyId, date, date);
        if (sameDay.Any(h => SameScope(h, holiday)))
            throw new ConflictException(DUPLICATE_MESSAGE);

        try
        {
            holiday = await _holidayRepository.InsertAsync(holiday);
        }
        catch (UniqueConstraintViolationException)
        {
            // Corrida: outro feriado com a mesma data e abrangência foi gravado entre a checagem e a gravação.
            throw new ConflictException(DUPLICATE_MESSAGE);
        }

        holiday.Region = region;
        holiday.Team = team;
        _logger.LogInformation(
            "Feriado {HolidayId} ({Date}, {Scope}) criado na empresa {CompanyId} pelo usuário {UserId}.",
            holiday.HolidayId, holiday.Date, holiday.Scope, companyId, userId);
        return ToInfo(holiday);
    }

    public async Task<HolidayInfo> RenameAsync(long companyId, long userId, long holidayId, HolidayUpdateInfo info)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        await _updateValidator.EnsureValidAsync(info);
        var holiday = await RequireHolidayAsync(companyId, holidayId);
        holiday.Rename(info.Name);
        await _holidayRepository.UpdateAsync(holiday);

        _logger.LogInformation("Feriado {HolidayId} renomeado na empresa {CompanyId} pelo usuário {UserId}.", holiday.HolidayId, companyId, userId);
        return ToInfo(holiday);
    }

    public async Task DeleteAsync(long companyId, long userId, long holidayId)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        var holiday = await RequireHolidayAsync(companyId, holidayId);
        await _holidayRepository.DeleteAsync(holiday);
        _logger.LogInformation(
            "Feriado {HolidayId} ({Date}) excluído na empresa {CompanyId} pelo usuário {UserId}.",
            holiday.HolidayId, holiday.Date, companyId, userId);
    }

    public async Task<NationalHolidaysImportResult> ImportNationalAsync(long companyId, long userId, int? year)
    {
        var access = await _accessPolicy.RequireOwnerAsync(companyId, userId);
        var selected = await ResolveYearAsync(companyId, year);
        var national = BrazilNationalHolidays.For(selected);

        // Idempotente (R-05): data que já tem feriado da empresa inteira (importado ou cadastrado à mão) é pulada;
        // os removidos voltam.
        var taken = await CompanyWideDatesAsync(companyId, selected);
        var now = _clock.UtcNow;
        var missing = national
            .Where(n => !taken.Contains(n.Date))
            .Select(n => Holiday.Create(
                companyId, n.Date, n.Name, HolidayScope.Company, null, null, access.MemberId!.Value, now, n.Key))
            .ToList();

        var added = 0;
        try
        {
            await _holidayRepository.InsertManyAsync(missing);
            added = missing.Count;
        }
        catch (UniqueConstraintViolationException)
        {
            // Importação concorrente: refaz um a um, pulando os que a outra já gravou.
            taken = await CompanyWideDatesAsync(companyId, selected);
            foreach (var n in national.Where(n => !taken.Contains(n.Date)))
            {
                try
                {
                    await _holidayRepository.InsertAsync(Holiday.Create(
                        companyId, n.Date, n.Name, HolidayScope.Company, null, null, access.MemberId!.Value, now, n.Key));
                    added++;
                }
                catch (UniqueConstraintViolationException)
                {
                    // Já gravado em paralelo: conta como pulado.
                }
            }
        }

        _logger.LogInformation(
            "Feriados nacionais de {Year} importados na empresa {CompanyId} pelo usuário {UserId}: {Added} incluídos, {Skipped} já existentes.",
            selected, companyId, userId, added, national.Count - added);
        return new NationalHolidaysImportResult { Added = added, Skipped = national.Count - added };
    }

    // ---------- Auxiliares ----------

    private async Task<HashSet<DateOnly>> CompanyWideDatesAsync(long companyId, int year) =>
        (await _holidayRepository.ListByCompanyAsync(companyId, new DateOnly(year, 1, 1), new DateOnly(year, 12, 31)))
            .Where(h => h.Scope == HolidayScope.Company)
            .Select(h => h.Date)
            .ToHashSet();

    private async Task<int> ResolveYearAsync(long companyId, int? year)
    {
        if (year != null)
        {
            if (year < BrazilNationalHolidays.MIN_YEAR || year > BrazilNationalHolidays.MAX_YEAR)
                throw new ValidationException("year", YEAR_INVALID_MESSAGE);
            return year.Value;
        }
        var company = await _companyRepository.GetByIdAsync(companyId)
            ?? throw new NotFoundException(AccessContext.COMPANY_NOT_FOUND_MESSAGE);
        return _companyClock.TodayLocal(company.TimeZone).Year;
    }

    private async Task<Holiday> RequireHolidayAsync(long companyId, long holidayId) =>
        await _holidayRepository.GetByIdAsync(companyId, holidayId)
            ?? throw new NotFoundException(HOLIDAY_NOT_FOUND_MESSAGE);

    private static bool SameScope(Holiday a, Holiday b) =>
        a.Scope == b.Scope && a.RegionId == b.RegionId && a.TeamId == b.TeamId;

    public static HolidayInfo ToInfo(Holiday holiday) => new()
    {
        HolidayId = holiday.HolidayId,
        Date = holiday.Date,
        Name = holiday.Name,
        Scope = ApiText.Of(holiday.Scope),
        Region = holiday.Scope == HolidayScope.Region && holiday.RegionId != null
            ? new HolidayTargetRef { Id = holiday.RegionId.Value, Name = holiday.Region?.Name ?? string.Empty }
            : null,
        Team = holiday.Scope == HolidayScope.Team && holiday.TeamId != null
            ? new HolidayTargetRef { Id = holiday.TeamId.Value, Name = holiday.Team?.Name ?? string.Empty }
            : null,
        National = holiday.IsNational
    };
}
