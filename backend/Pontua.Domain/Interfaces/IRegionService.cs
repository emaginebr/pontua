using Pontua.DTO.Regions;

namespace Pontua.Domain.Interfaces;

/// <summary>Regiões da empresa (014, contracts/api.md › Regiões). Só o responsável (403 para os demais).</summary>
public interface IRegionService
{
    Task<List<RegionInfo>> ListAsync(long companyId, long userId);

    Task<RegionInfo> CreateAsync(long companyId, long userId, RegionInsertInfo info);

    Task<RegionInfo> RenameAsync(long companyId, long userId, long regionId, RegionInsertInfo info);

    /// <summary>Remove a região; 409 se usada por equipe ou feriado.</summary>
    Task DeleteAsync(long companyId, long userId, long regionId);
}
