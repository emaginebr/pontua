using Pontua.Domain.Models;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Tests.Domain.Support;

/// <summary>
/// <see cref="IDayJustificationRepository{TJustification}"/> em memória (012). Simula o índice único parcial
/// <c>(member_id, work_date) WHERE status IN (pending, approved)</c> e, com <see cref="FailNextUpdate"/>, a perda da
/// corrida na transição condicionada ao status.
/// </summary>
internal sealed class JustificationStore : IDayJustificationRepository<DayJustification>
{
    private long _nextId = 900;

    public List<DayJustification> Items { get; } = new();

    /// <summary>A próxima <see cref="UpdateAsync"/> devolve <c>false</c> (outra operação mudou o status antes).</summary>
    public bool FailNextUpdate { get; set; }

    /// <summary>A próxima inserção viola o índice único (corrida entre a checagem e a gravação).</summary>
    public bool FailNextInsert { get; set; }

    public int ListActiveCalls { get; private set; }

    public DayJustification Add(DayJustification justification)
    {
        justification.DayJustificationId = ++_nextId;
        Items.Add(justification);
        return justification;
    }

    public Task<DayJustification?> GetByIdAsync(long companyId, long justificationId) =>
        Task.FromResult(Items.FirstOrDefault(j => j.CompanyId == companyId && j.DayJustificationId == justificationId));

    public Task<List<DayJustification>> ListActiveAsync(long companyId, DateOnly start, DateOnly end, IEnumerable<long>? memberIds = null)
    {
        ListActiveCalls++;
        return Task.FromResult(InRange(companyId, start, end, memberIds).Where(j => j.IsActive).ToList());
    }

    public Task<List<DayJustification>> ListLatestRejectedAsync(long companyId, DateOnly start, DateOnly end, IEnumerable<long>? memberIds = null) =>
        Task.FromResult(InRange(companyId, start, end, memberIds)
            .Where(j => j.Status == Pontua.Domain.Enums.JustificationStatus.Rejected)
            .GroupBy(j => (j.MemberId, j.WorkDate))
            .Select(g => g.OrderByDescending(j => j.ReviewedAt ?? j.CreatedAt).ThenByDescending(j => j.DayJustificationId).First())
            .ToList());

    public Task<DayJustification> InsertAsync(DayJustification justification)
    {
        if (FailNextInsert || (justification.IsActive
                               && Items.Any(j => j.IsActive && j.MemberId == justification.MemberId && j.WorkDate == justification.WorkDate)))
        {
            FailNextInsert = false;
            throw new UniqueConstraintViolationException("ix_day_justifications_member_active");
        }
        return Task.FromResult(Add(justification));
    }

    public Task<bool> UpdateAsync(DayJustification justification)
    {
        if (!FailNextUpdate)
            return Task.FromResult(true);
        FailNextUpdate = false;
        return Task.FromResult(false);
    }

    private IEnumerable<DayJustification> InRange(long companyId, DateOnly start, DateOnly end, IEnumerable<long>? memberIds)
    {
        var ids = memberIds?.ToHashSet();
        return Items.Where(j => j.CompanyId == companyId && j.WorkDate >= start && j.WorkDate <= end
                                && (ids == null || ids.Contains(j.MemberId)));
    }
}
