using Microsoft.EntityFrameworkCore;
using Pontua.Domain.Enums;
using Pontua.Domain.Models;
using Pontua.Infra.Context;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Infra.Repository;

/// <summary>Justificativas de dia (012). O status é token de concorrência: a transição só grava se não mudou.</summary>
public class DayJustificationRepository : IDayJustificationRepository<DayJustification>
{
    private readonly PontuaContext _context;

    public DayJustificationRepository(PontuaContext context)
    {
        _context = context;
    }

    public Task<DayJustification?> GetByIdAsync(long companyId, long justificationId) =>
        _context.DayJustifications.FirstOrDefaultAsync(j => j.CompanyId == companyId && j.DayJustificationId == justificationId);

    public Task<List<DayJustification>> ListActiveAsync(long companyId, DateOnly start, DateOnly end, IEnumerable<long>? memberIds = null) =>
        InRange(companyId, start, end, memberIds)
            .Where(j => j.Status == JustificationStatus.Pending || j.Status == JustificationStatus.Approved)
            .AsNoTracking()
            .ToListAsync();

    public async Task<List<DayJustification>> ListLatestRejectedAsync(long companyId, DateOnly start, DateOnly end, IEnumerable<long>? memberIds = null)
    {
        var rejected = await InRange(companyId, start, end, memberIds)
            .Where(j => j.Status == JustificationStatus.Rejected)
            .AsNoTracking()
            .ToListAsync();
        return rejected
            .GroupBy(j => (j.MemberId, j.WorkDate))
            .Select(g => g.OrderByDescending(j => j.ReviewedAt ?? j.CreatedAt).ThenByDescending(j => j.DayJustificationId).First())
            .ToList();
    }

    public async Task<DayJustification> InsertAsync(DayJustification justification)
    {
        _context.DayJustifications.Add(justification);
        try
        {
            await _context.SaveChangesOrUniqueViolationAsync();
        }
        catch (UniqueConstraintViolationException)
        {
            // Sem transação aberta não há rollback para limpar o ChangeTracker: desanexa a entidade recusada.
            _context.Entry(justification).State = EntityState.Detached;
            throw;
        }
        return justification;
    }

    public async Task<bool> UpdateAsync(DayJustification justification)
    {
        try
        {
            await _context.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            _context.Entry(justification).State = EntityState.Detached;
            return false;
        }
    }

    private IQueryable<DayJustification> InRange(long companyId, DateOnly start, DateOnly end, IEnumerable<long>? memberIds)
    {
        var query = _context.DayJustifications.Where(j => j.CompanyId == companyId && j.WorkDate >= start && j.WorkDate <= end);
        if (memberIds != null)
        {
            var ids = memberIds.Distinct().ToList();
            query = query.Where(j => ids.Contains(j.MemberId));
        }
        return query;
    }
}
