namespace Pontua.Infra.Interfaces.Repository;

/// <summary>
/// Feriados da empresa (<c>holidays</c>, 014). No máximo um por data e abrangência (índices únicos parciais por escopo:
/// empresa, região ou equipe); violação → <see cref="UniqueConstraintViolationException"/>.
/// </summary>
public interface IHolidayRepository<THoliday>
    where THoliday : class
{
    /// <summary>Feriado da empresa (rastreado); nulo se não existir ou for de outra empresa.</summary>
    Task<THoliday?> GetByIdAsync(long companyId, long holidayId);

    /// <summary>
    /// Feriados da empresa com data em <c>[start, end]</c>, por data, sem rastreamento — uma consulta, usada pelo
    /// calendário de feriados da resolução de jornada (R-01) e pela listagem do ano (com região e equipe quando
    /// <paramref name="includeTargets"/>).
    /// </summary>
    Task<List<THoliday>> ListByCompanyAsync(long companyId, DateOnly start, DateOnly end, bool includeTargets = false);

    /// <summary>Grava um feriado. Duplicado (mesma data e abrangência, inclusive concorrente) → <see cref="UniqueConstraintViolationException"/>.</summary>
    Task<THoliday> InsertAsync(THoliday holiday);

    /// <summary>Grava vários feriados de uma vez (importação). Duplicado → <see cref="UniqueConstraintViolationException"/>.</summary>
    Task InsertManyAsync(IEnumerable<THoliday> holidays);

    Task<THoliday> UpdateAsync(THoliday holiday);

    Task DeleteAsync(THoliday holiday);
}
