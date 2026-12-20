namespace Pontua.Infra.Interfaces.Repository;

/// <summary>Uso de uma região: equipes (não excluídas) e feriados regionais que a referenciam.</summary>
public sealed record RegionUsage(int TeamCount, int HolidayCount)
{
    public static readonly RegionUsage None = new(0, 0);

    public bool InUse => TeamCount > 0 || HolidayCount > 0;
}

/// <summary>Regiões da empresa (<c>regions</c>, 014). Nome único por empresa sem diferenciar maiúsculas (índice por expressão).</summary>
public interface IRegionRepository<TRegion>
    where TRegion : class
{
    /// <summary>Região da empresa (rastreada); nula se não existir ou for de outra empresa.</summary>
    Task<TRegion?> GetByIdAsync(long companyId, long regionId);

    /// <summary>Regiões da empresa por nome.</summary>
    Task<List<TRegion>> ListByCompanyAsync(long companyId);

    /// <summary>Regiões pelos ids (sem rastreamento), para montar <c>TeamInfo.region</c> em lote.</summary>
    Task<List<TRegion>> ListByIdsAsync(IEnumerable<long> regionIds);

    Task<bool> ExistsNameAsync(long companyId, string name, long? exceptRegionId = null);

    /// <summary>Uso por região da empresa (só as usadas aparecem): uma consulta por tabela.</summary>
    Task<Dictionary<long, RegionUsage>> CountUsageAsync(long companyId, long? regionId = null);

    /// <summary>Índice único <c>(company_id, lower(name))</c> violado → <see cref="UniqueConstraintViolationException"/>.</summary>
    Task<TRegion> InsertAsync(TRegion region);

    /// <summary>Índice único <c>(company_id, lower(name))</c> violado → <see cref="UniqueConstraintViolationException"/>.</summary>
    Task<TRegion> UpdateAsync(TRegion region);

    /// <summary>Remove a região. Referenciada em paralelo por equipe ou feriado → <see cref="ForeignKeyViolationException"/>.</summary>
    Task DeleteAsync(TRegion region);
}
