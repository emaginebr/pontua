using Pontua.DTO.Holidays;

namespace Pontua.Domain.Interfaces;

/// <summary>Feriados da empresa (014, contracts/api.md › Feriados). Só o responsável (403 para os demais).</summary>
public interface IHolidayService
{
    /// <summary>Feriados do ano (padrão: ano corrente no fuso da empresa), por data.</summary>
    Task<List<HolidayInfo>> ListAsync(long companyId, long userId, int? year);

    Task<HolidayInfo> CreateAsync(long companyId, long userId, HolidayInsertInfo info);

    Task<HolidayInfo> RenameAsync(long companyId, long userId, long holidayId, HolidayUpdateInfo info);

    Task DeleteAsync(long companyId, long userId, long holidayId);

    /// <summary>Inclui os feriados nacionais do ano que faltam (idempotente).</summary>
    Task<NationalHolidaysImportResult> ImportNationalAsync(long companyId, long userId, int? year);
}
