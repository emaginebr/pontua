using Microsoft.EntityFrameworkCore;
using Npgsql;
using Pontua.Domain.Enums;
using Pontua.Domain.Models;
using Pontua.Infra.Context;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Infra.Repository;

public class RegionRepository : IRegionRepository<Region>
{
    private readonly PontuaContext _context;

    public RegionRepository(PontuaContext context)
    {
        _context = context;
    }

    public Task<Region?> GetByIdAsync(long companyId, long regionId) =>
        _context.Regions.FirstOrDefaultAsync(r => r.CompanyId == companyId && r.RegionId == regionId);

    public Task<List<Region>> ListByCompanyAsync(long companyId) =>
        _context.Regions.AsNoTracking()
            .Where(r => r.CompanyId == companyId)
            .OrderBy(r => r.Name)
            .ToListAsync();

    public Task<List<Region>> ListByIdsAsync(IEnumerable<long> regionIds)
    {
        var ids = regionIds.Distinct().ToList();
        if (ids.Count == 0)
            return Task.FromResult(new List<Region>());
        return _context.Regions.AsNoTracking().Where(r => ids.Contains(r.RegionId)).ToListAsync();
    }

    public Task<bool> ExistsNameAsync(long companyId, string name, long? exceptRegionId = null)
    {
        var normalized = name.Trim().ToLower();
        return _context.Regions.AnyAsync(r =>
            r.CompanyId == companyId
            && r.Name.ToLower() == normalized
            && (exceptRegionId == null || r.RegionId != exceptRegionId));
    }

    public async Task<Dictionary<long, RegionUsage>> CountUsageAsync(long companyId, long? regionId = null)
    {
        var teams = await _context.Teams.AsNoTracking()
            .Where(t => t.CompanyId == companyId && t.DeletedAt == null && t.RegionId != null
                && (regionId == null || t.RegionId == regionId))
            .GroupBy(t => t.RegionId!.Value)
            .Select(g => new { RegionId = g.Key, Count = g.Count() })
            .ToListAsync();
        var holidays = await _context.Holidays.AsNoTracking()
            .Where(h => h.CompanyId == companyId && h.Scope == HolidayScope.Region && h.RegionId != null
                && (regionId == null || h.RegionId == regionId))
            .GroupBy(h => h.RegionId!.Value)
            .Select(g => new { RegionId = g.Key, Count = g.Count() })
            .ToListAsync();

        var result = new Dictionary<long, RegionUsage>();
        foreach (var t in teams)
            result[t.RegionId] = new RegionUsage(t.Count, 0);
        foreach (var h in holidays)
            result[h.RegionId] = result.TryGetValue(h.RegionId, out var usage)
                ? usage with { HolidayCount = h.Count }
                : new RegionUsage(0, h.Count);
        return result;
    }

    public async Task<Region> InsertAsync(Region region)
    {
        _context.Regions.Add(region);
        await SaveOrDetachAsync(region);
        return region;
    }

    public async Task<Region> UpdateAsync(Region region)
    {
        if (_context.Entry(region).State == EntityState.Detached)
            _context.Regions.Update(region);
        await SaveOrDetachAsync(region);
        return region;
    }

    /// <summary>Região referenciada (equipe ou feriado gravados em paralelo) → <see cref="ForeignKeyViolationException"/>.</summary>
    public async Task DeleteAsync(Region region)
    {
        // Equipes excluídas não contam como uso, mas ainda apontam para a região: a referência é limpa antes
        // (inofensivo mesmo se a exclusão falhar depois).
        await _context.Teams
            .Where(t => t.RegionId == region.RegionId && t.DeletedAt != null)
            .ExecuteUpdateAsync(set => set.SetProperty(t => t.RegionId, (long?)null));

        _context.Regions.Remove(region);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation } pg)
        {
            _context.Entry(region).State = EntityState.Detached;
            throw new ForeignKeyViolationException(pg.ConstraintName, ex);
        }
    }

    /// <summary>Em violação de índice único, tira a região do ChangeTracker para não reenviar a alteração.</summary>
    private async Task SaveOrDetachAsync(Region region)
    {
        try
        {
            await _context.SaveChangesOrUniqueViolationAsync();
        }
        catch (UniqueConstraintViolationException)
        {
            _context.Entry(region).State = EntityState.Detached;
            throw;
        }
    }
}
