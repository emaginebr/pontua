using Pontua.Domain.Enums;
using Pontua.Domain.Models;
using Pontua.Infra.Context;
using Pontua.Infra.Interfaces.Repository;
using Microsoft.EntityFrameworkCore;

namespace Pontua.Infra.Repository;

/// <summary>
/// Assinatura, histórico de trocas e contagens de uso (004). A trava da empresa é a linha de
/// <c>company_subscriptions</c> (<c>SELECT … FOR UPDATE</c> na transação corrente, R-04), no mesmo padrão do
/// <see cref="NsrAllocator"/>.
/// </summary>
public class SubscriptionRepository : ISubscriptionRepository<CompanySubscription, PlanChange>
{
    private readonly PontuaContext _context;

    public SubscriptionRepository(PontuaContext context)
    {
        _context = context;
    }

    public async Task<CompanySubscription?> GetForUpdateAsync(long companyId)
    {
        if (_context.Database.CurrentTransaction == null)
            throw new InvalidOperationException("A assinatura só pode ser travada dentro de uma transação (R-04).");

        // Uma instância rastreada antes da trava pode estar desatualizada: o EF devolveria a cópia em memória.
        foreach (var tracked in _context.ChangeTracker.Entries<CompanySubscription>()
                     .Where(e => e.Entity.CompanyId == companyId).ToList())
            tracked.State = EntityState.Detached;

        // ToListAsync não compõe o SQL (o FOR UPDATE fica na consulta de fora).
        var rows = await _context.CompanySubscriptions
            .FromSqlInterpolated($"SELECT * FROM company_subscriptions WHERE company_id = {companyId} FOR UPDATE")
            .AsTracking()
            .ToListAsync();
        return rows.FirstOrDefault();
    }

    public Task<CompanySubscription?> GetAsync(long companyId) =>
        _context.CompanySubscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.CompanyId == companyId);

    public Task<CompanySubscription?> GetByProviderSubscriptionIdAsync(string providerSubscriptionId) =>
        _context.CompanySubscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.ProviderSubscriptionId == providerSubscriptionId);

    public Task<List<long>> ListCompanyIdsDueForTurnoverAsync(DateTime utcNow, int take) =>
        _context.CompanySubscriptions.AsNoTracking()
            .Where(s => s.CurrentPeriodEnd != null && s.CurrentPeriodEnd <= utcNow && s.BlockedAt == null)
            .OrderBy(s => s.CurrentPeriodEnd).ThenBy(s => s.CompanyId)
            .Select(s => s.CompanyId)
            .Take(take)
            .ToListAsync();

    public Task<List<long>> ListCompanyIdsWithProviderSubscriptionAsync(int take) =>
        _context.CompanySubscriptions.AsNoTracking()
            .Where(s => s.ProviderSubscriptionId != null && s.ProviderCancelPendingAt == null && s.Plan != PlanCode.Free)
            .OrderBy(s => s.CompanyId)
            .Select(s => s.CompanyId)
            .Take(take)
            .ToListAsync();

    public Task<List<long>> ListCompanyIdsWithProviderCancelPendingAsync(int take) =>
        _context.CompanySubscriptions.AsNoTracking()
            .Where(s => s.ProviderCancelPendingAt != null)
            .OrderBy(s => s.ProviderCancelPendingAt).ThenBy(s => s.CompanyId)
            .Select(s => s.CompanyId)
            .Take(take)
            .ToListAsync();

    public async Task<CompanySubscription> InsertAsync(CompanySubscription subscription)
    {
        _context.CompanySubscriptions.Add(subscription);
        await _context.SaveChangesOrUniqueViolationAsync();
        return subscription;
    }

    public async Task<CompanySubscription> UpdateAsync(CompanySubscription subscription)
    {
        if (_context.Entry(subscription).State == EntityState.Detached)
            _context.CompanySubscriptions.Update(subscription);
        await _context.SaveChangesAsync();
        return subscription;
    }

    public async Task<PlanChange> InsertChangeAsync(PlanChange change)
    {
        _context.PlanChanges.Add(change);
        await _context.SaveChangesAsync();
        return change;
    }

    public Task<List<PlanChange>> ListChangesAsync(long companyId, int take) =>
        _context.PlanChanges.AsNoTracking()
            .Where(c => c.CompanyId == companyId)
            .OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.PlanChangeId)
            .Take(take)
            .ToListAsync();

    public Task<int> CountActiveMembersAsync(long companyId) =>
        _context.Members.CountAsync(m => m.CompanyId == companyId && m.Status == MemberStatus.Active);

    public Task<int> SumReservedSeatsAsync(long companyId, DateTime utcNow, long? excludeInvitationId = null) =>
        _context.Invitations
            .Where(i => i.CompanyId == companyId
                        && i.RevokedAt == null
                        && i.ExpiresAt > utcNow
                        && i.AcceptedCount < i.MaxUses
                        && (excludeInvitationId == null || i.InvitationId != excludeInvitationId))
            .SumAsync(i => i.MaxUses - i.AcceptedCount);

    public Task<int> CountActiveTeamsAsync(long companyId) =>
        _context.Teams.CountAsync(t => t.CompanyId == companyId && t.DeletedAt == null);

    public Task<int> CountActivePositionsAsync(long companyId) =>
        _context.Positions.CountAsync(p => p.CompanyId == companyId && p.ArchivedAt == null);
}
