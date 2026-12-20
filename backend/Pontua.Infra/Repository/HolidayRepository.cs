using Microsoft.EntityFrameworkCore;
using Pontua.Domain.Models;
using Pontua.Infra.Context;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Infra.Repository;

public class HolidayRepository : IHolidayRepository<Holiday>
{
    private readonly PontuaContext _context;

    public HolidayRepository(PontuaContext context)
    {
        _context = context;
    }

    public Task<Holiday?> GetByIdAsync(long companyId, long holidayId) =>
        _context.Holidays
            .Include(h => h.Region)
            .Include(h => h.Team)
            .FirstOrDefaultAsync(h => h.CompanyId == companyId && h.HolidayId == holidayId);

    public Task<List<Holiday>> ListByCompanyAsync(long companyId, DateOnly start, DateOnly end, bool includeTargets = false)
    {
        var query = _context.Holidays.AsNoTracking()
            .Where(h => h.CompanyId == companyId && h.Date >= start && h.Date <= end);
        if (includeTargets)
            query = query.Include(h => h.Region).Include(h => h.Team);
        return query.OrderBy(h => h.Date).ThenBy(h => h.Scope).ThenBy(h => h.Name).ToListAsync();
    }

    public async Task<Holiday> InsertAsync(Holiday holiday)
    {
        _context.Holidays.Add(holiday);
        await SaveOrDetachAsync(new[] { holiday });
        return holiday;
    }

    public async Task InsertManyAsync(IEnumerable<Holiday> holidays)
    {
        var list = holidays.ToList();
        if (list.Count == 0)
            return;
        _context.Holidays.AddRange(list);
        await SaveOrDetachAsync(list);
    }

    public async Task<Holiday> UpdateAsync(Holiday holiday)
    {
        if (_context.Entry(holiday).State == EntityState.Detached)
            _context.Holidays.Update(holiday);
        await _context.SaveChangesAsync();
        return holiday;
    }

    public async Task DeleteAsync(Holiday holiday)
    {
        _context.Holidays.Remove(holiday);
        await _context.SaveChangesAsync();
    }

    /// <summary>Em violação de índice único (duplicado, inclusive concorrente), tira os feriados do ChangeTracker.</summary>
    private async Task SaveOrDetachAsync(IEnumerable<Holiday> holidays)
    {
        try
        {
            await _context.SaveChangesOrUniqueViolationAsync();
        }
        catch (UniqueConstraintViolationException)
        {
            foreach (var holiday in holidays)
                _context.Entry(holiday).State = EntityState.Detached;
            throw;
        }
    }
}
