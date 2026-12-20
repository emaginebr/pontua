using FluentValidation;
using Microsoft.Extensions.Logging;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Validators;
using Pontua.DTO.Regions;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>Regiões da empresa (014, FR-006): nome único por empresa; excluir só se não usada por equipe ou feriado.</summary>
public class RegionService : IRegionService
{
    public const string REGION_NOT_FOUND_MESSAGE = "Região não encontrada.";
    public const string DUPLICATE_NAME_MESSAGE = "Já existe uma região com este nome.";
    public const string IN_USE_MESSAGE = "A região está em uso por {0} equipe(s) e {1} feriado(s) e não pode ser excluída.";

    private readonly IRegionRepository<Region> _regionRepository;
    private readonly ICompanyAccessPolicy _accessPolicy;
    private readonly IClock _clock;
    private readonly IValidator<RegionInsertInfo> _validator;
    private readonly ILogger<RegionService> _logger;

    public RegionService(
        IRegionRepository<Region> regionRepository,
        ICompanyAccessPolicy accessPolicy,
        IClock clock,
        IValidator<RegionInsertInfo> validator,
        ILogger<RegionService> logger)
    {
        _regionRepository = regionRepository;
        _accessPolicy = accessPolicy;
        _clock = clock;
        _validator = validator;
        _logger = logger;
    }

    public async Task<List<RegionInfo>> ListAsync(long companyId, long userId)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        var regions = await _regionRepository.ListByCompanyAsync(companyId);
        var usage = await _regionRepository.CountUsageAsync(companyId);
        return regions
            .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(r => ToInfo(r, usage.GetValueOrDefault(r.RegionId) ?? RegionUsage.None))
            .ToList();
    }

    public async Task<RegionInfo> CreateAsync(long companyId, long userId, RegionInsertInfo info)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        await _validator.EnsureValidAsync(info);
        var name = info.Name.Trim();
        if (await _regionRepository.ExistsNameAsync(companyId, name))
            throw new ConflictException(DUPLICATE_NAME_MESSAGE);

        var now = _clock.UtcNow;
        var region = new Region { CompanyId = companyId, Name = name, CreatedAt = now, UpdatedAt = now };
        try
        {
            region = await _regionRepository.InsertAsync(region);
        }
        catch (UniqueConstraintViolationException)
        {
            throw new ConflictException(DUPLICATE_NAME_MESSAGE);
        }

        _logger.LogInformation("Região {RegionId} criada na empresa {CompanyId} pelo usuário {UserId}.", region.RegionId, companyId, userId);
        return ToInfo(region, RegionUsage.None);
    }

    public async Task<RegionInfo> RenameAsync(long companyId, long userId, long regionId, RegionInsertInfo info)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        await _validator.EnsureValidAsync(info);
        var region = await RequireRegionAsync(companyId, regionId);
        var name = info.Name.Trim();
        if (await _regionRepository.ExistsNameAsync(companyId, name, region.RegionId))
            throw new ConflictException(DUPLICATE_NAME_MESSAGE);

        region.Name = name;
        region.UpdatedAt = _clock.UtcNow;
        try
        {
            await _regionRepository.UpdateAsync(region);
        }
        catch (UniqueConstraintViolationException)
        {
            throw new ConflictException(DUPLICATE_NAME_MESSAGE);
        }

        _logger.LogInformation("Região {RegionId} renomeada na empresa {CompanyId} pelo usuário {UserId}.", region.RegionId, companyId, userId);
        var usage = await _regionRepository.CountUsageAsync(companyId, region.RegionId);
        return ToInfo(region, usage.GetValueOrDefault(region.RegionId) ?? RegionUsage.None);
    }

    public async Task DeleteAsync(long companyId, long userId, long regionId)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        var region = await RequireRegionAsync(companyId, regionId);
        var usage = (await _regionRepository.CountUsageAsync(companyId, region.RegionId)).GetValueOrDefault(region.RegionId) ?? RegionUsage.None;
        if (usage.InUse)
            throw new ConflictException(string.Format(IN_USE_MESSAGE, usage.TeamCount, usage.HolidayCount));

        try
        {
            await _regionRepository.DeleteAsync(region);
        }
        catch (ForeignKeyViolationException)
        {
            // Corrida: uma equipe ou um feriado passou a usar a região entre a checagem e a exclusão.
            usage = (await _regionRepository.CountUsageAsync(companyId, region.RegionId)).GetValueOrDefault(region.RegionId) ?? RegionUsage.None;
            throw new ConflictException(string.Format(IN_USE_MESSAGE, usage.TeamCount, usage.HolidayCount));
        }
        _logger.LogInformation("Região {RegionId} excluída na empresa {CompanyId} pelo usuário {UserId}.", region.RegionId, companyId, userId);
    }

    private async Task<Region> RequireRegionAsync(long companyId, long regionId) =>
        await _regionRepository.GetByIdAsync(companyId, regionId)
            ?? throw new NotFoundException(REGION_NOT_FOUND_MESSAGE);

    private static RegionInfo ToInfo(Region region, RegionUsage usage) => new()
    {
        RegionId = region.RegionId,
        Name = region.Name,
        TeamCount = usage.TeamCount,
        HolidayCount = usage.HolidayCount
    };
}
