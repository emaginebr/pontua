using Microsoft.EntityFrameworkCore;
using Pontua.Domain.Enums;
using Pontua.Domain.Models;
using Pontua.Infra.Context;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Infra.Repository;

/// <summary>
/// Dados de cobrança, cobranças e avisos do provedor (005), cartão salvo e rodadas da conciliação (008). Leituras "para alteração" descartam a cópia rastreada e
/// relêem do banco (o chamador já travou a assinatura, R-04), no mesmo padrão do <see cref="SubscriptionRepository"/>.
/// </summary>
public class BillingRepository
    : IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent, CompanySavedCard, PaymentReconciliationRun>
{
    private readonly PontuaContext _context;

    public BillingRepository(PontuaContext context)
    {
        _context = context;
    }

    // ---------- Dados de cobrança ----------

    public Task<CompanyBillingProfile?> GetProfileAsync(long companyId) =>
        _context.CompanyBillingProfiles.AsTracking().FirstOrDefaultAsync(p => p.CompanyId == companyId);

    public Task<bool> HasProfileAsync(long companyId) =>
        _context.CompanyBillingProfiles.AnyAsync(p => p.CompanyId == companyId);

    public async Task<CompanyBillingProfile> InsertProfileAsync(CompanyBillingProfile profile)
    {
        _context.CompanyBillingProfiles.Add(profile);
        try
        {
            await _context.SaveChangesOrUniqueViolationAsync();
        }
        catch (UniqueConstraintViolationException)
        {
            _context.Entry(profile).State = EntityState.Detached;
            throw;
        }

        return profile;
    }

    public async Task<CompanyBillingProfile> UpdateProfileAsync(CompanyBillingProfile profile)
    {
        if (_context.Entry(profile).State == EntityState.Detached)
            _context.CompanyBillingProfiles.Update(profile);
        await _context.SaveChangesAsync();
        return profile;
    }

    // ---------- Cobranças ----------

    public async Task<Payment?> GetPaymentAsync(long paymentId)
    {
        Detach(p => p.PaymentId == paymentId);
        return await _context.Payments.AsTracking().FirstOrDefaultAsync(p => p.PaymentId == paymentId);
    }

    public async Task<Payment?> GetPaymentByProviderIdAsync(string providerPaymentId)
    {
        Detach(p => p.ProviderPaymentId == providerPaymentId);
        return await _context.Payments.AsTracking().FirstOrDefaultAsync(p => p.ProviderPaymentId == providerPaymentId);
    }

    public Task<List<Payment>> ListPendingChangeAttemptsAsync(long companyId) =>
        _context.Payments.AsTracking()
            .Where(p => p.CompanyId == companyId
                        && (p.Kind == PaymentKind.Contract || p.Kind == PaymentKind.Change)
                        && p.Status == PaymentStatus.Pending)
            .ToListAsync();

    public Task<Payment?> GetOpenRenewalAsync(long companyId) =>
        _context.Payments.AsTracking()
            .Where(p => p.CompanyId == companyId && p.Kind == PaymentKind.Renewal
                        && (p.Status == PaymentStatus.Pending || p.Status == PaymentStatus.Overdue))
            .OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.PaymentId)
            .FirstOrDefaultAsync();

    public Task<List<Payment>> ListOpenRenewalsAsync(long companyId) =>
        _context.Payments.AsTracking()
            .Where(p => p.CompanyId == companyId && p.Kind == PaymentKind.Renewal
                        && (p.Status == PaymentStatus.Pending || p.Status == PaymentStatus.Overdue))
            .ToListAsync();

    public Task<Payment?> GetConfirmedRenewalStartingAtAsync(long companyId, DateTime periodStart) =>
        _context.Payments.AsTracking()
            .Where(p => p.CompanyId == companyId && p.Kind == PaymentKind.Renewal
                        && p.Status == PaymentStatus.Confirmed && p.PeriodStart == periodStart)
            .OrderByDescending(p => p.PaymentId)
            .FirstOrDefaultAsync();

    public Task<Payment?> GetConfirmedPaymentOpeningPeriodAsync(long companyId, DateTime periodStart) =>
        _context.Payments.AsNoTracking()
            .Where(p => p.CompanyId == companyId && p.Status == PaymentStatus.Confirmed && p.PeriodStart == periodStart)
            .OrderByDescending(p => p.PaymentId)
            .FirstOrDefaultAsync();

    public Task<Payment?> GetOpenPaymentAsync(long companyId) =>
        _context.Payments.AsNoTracking()
            .Where(p => p.CompanyId == companyId && (p.Status == PaymentStatus.Pending || p.Status == PaymentStatus.Overdue))
            .OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.PaymentId)
            .FirstOrDefaultAsync();

    public Task<Payment?> GetOpenChangeAttemptAsync(long companyId) =>
        _context.Payments.AsNoTracking()
            .Where(p => p.CompanyId == companyId
                        && (p.Kind == PaymentKind.Contract || p.Kind == PaymentKind.Change)
                        && (p.Status == PaymentStatus.Pending || p.Status == PaymentStatus.Overdue))
            .OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.PaymentId)
            .FirstOrDefaultAsync();

    public Task<List<Payment>> ListOpenPaymentsAsync(long companyId) =>
        _context.Payments.AsNoTracking()
            .Where(p => p.CompanyId == companyId && p.ProviderPaymentId != null
                        && (p.Status == PaymentStatus.Pending || p.Status == PaymentStatus.Overdue))
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync();

    public Task<List<Payment>> ListPaymentsAsync(long companyId, int take) =>
        _context.Payments.AsNoTracking()
            .Where(p => p.CompanyId == companyId)
            .OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.PaymentId)
            .Take(take)
            .ToListAsync();

    public async Task<Payment> InsertPaymentAsync(Payment payment)
    {
        _context.Payments.Add(payment);
        await _context.SaveChangesOrUniqueViolationAsync();
        return payment;
    }

    public async Task<Payment> UpdatePaymentAsync(Payment payment)
    {
        if (_context.Entry(payment).State == EntityState.Detached)
            _context.Payments.Update(payment);
        await _context.SaveChangesAsync();
        return payment;
    }

    public async Task<bool> TryMarkAppliedAsync(long paymentId, DateTime appliedAt)
    {
        int affected;
        if (_context.Database.IsRelational())
        {
            // Atômico entre réplicas e requisições concorrentes: só uma chamada vê applied_at nulo (R-04).
            affected = await _context.Payments
                .Where(p => p.PaymentId == paymentId && p.AppliedAt == null)
                .ExecuteUpdateAsync(set => set
                    .SetProperty(p => p.AppliedAt, appliedAt)
                    .SetProperty(p => p.Status, PaymentStatus.Confirmed)
                    .SetProperty(p => p.ConfirmedAt, p => p.ConfirmedAt ?? appliedAt)
                    .SetProperty(p => p.UpdatedAt, appliedAt));
        }
        else
        {
            // EF InMemory (testes) não tem ExecuteUpdate: mesma semântica sobre a entidade rastreada.
            var payment = await _context.Payments.AsTracking().FirstOrDefaultAsync(p => p.PaymentId == paymentId && p.AppliedAt == null);
            if (payment != null)
            {
                payment.AppliedAt = appliedAt;
                payment.Status = PaymentStatus.Confirmed;
                payment.ConfirmedAt ??= appliedAt;
                payment.UpdatedAt = appliedAt;
                await _context.SaveChangesAsync();
            }

            affected = payment == null ? 0 : 1;
        }

        if (affected > 0)
        {
            // A cópia rastreada (se houver) passa a refletir o banco.
            foreach (var tracked in _context.ChangeTracker.Entries<Payment>().Where(e => e.Entity.PaymentId == paymentId))
            {
                tracked.Entity.AppliedAt = appliedAt;
                tracked.Entity.Status = PaymentStatus.Confirmed;
                tracked.Entity.ConfirmedAt ??= appliedAt;
                tracked.Entity.UpdatedAt = appliedAt;
                tracked.State = EntityState.Unchanged;
            }
        }

        return affected > 0;
    }

    public Task<List<Payment>> ListPaymentsToReconcileAsync(DateTime syncedBefore, int take) =>
        _context.Payments.AsNoTracking()
            .Where(p => p.ProviderPaymentId != null
                        && (p.Status == PaymentStatus.Pending || p.Status == PaymentStatus.Overdue)
                        && (p.LastSyncedAt == null || p.LastSyncedAt < syncedBefore))
            .OrderBy(p => p.LastSyncedAt ?? p.CreatedAt).ThenBy(p => p.PaymentId)
            .Take(take)
            .ToListAsync();

    public Task<List<Payment>> ListUnlinkedChangeAttemptsAsync(DateTime createdBefore, int take) =>
        _context.Payments.AsNoTracking()
            .Where(p => p.ProviderPaymentId == null
                        && (p.Kind == PaymentKind.Contract || p.Kind == PaymentKind.Change)
                        && p.Status == PaymentStatus.Pending
                        && p.CreatedAt < createdBefore)
            .OrderBy(p => p.CreatedAt).ThenBy(p => p.PaymentId)
            .Take(take)
            .ToListAsync();

    // ---------- Avisos ----------

    public async Task<bool> TryInsertEventAsync(PaymentWebhookEvent webhookEvent)
    {
        _context.PaymentWebhookEvents.Add(webhookEvent);
        try
        {
            await _context.SaveChangesOrUniqueViolationAsync();
            return true;
        }
        catch (UniqueConstraintViolationException)
        {
            _context.Entry(webhookEvent).State = EntityState.Detached;
            return false;
        }
    }

    public Task<List<long>> ListCompanyIdsWithProviderNotificationsPendingAsync(int take) =>
        _context.CompanyBillingProfiles.AsNoTracking()
            .Where(p => p.ProviderCustomerId != null && p.ProviderNotificationsDisabledAt == null)
            .OrderBy(p => p.CompanyId)
            .Select(p => p.CompanyId)
            .Take(take)
            .ToListAsync();

    public async Task UpdateEventAsync(PaymentWebhookEvent webhookEvent)
    {
        if (_context.Entry(webhookEvent).State == EntityState.Detached)
            _context.PaymentWebhookEvents.Update(webhookEvent);
        await _context.SaveChangesAsync();
    }

    // ---------- Cartão salvo (008, R-10) ----------

    public Task<CompanySavedCard?> GetSavedCardAsync(long companyId) =>
        _context.CompanySavedCards.AsTracking().FirstOrDefaultAsync(c => c.CompanyId == companyId);

    public async Task<CompanySavedCard> UpsertSavedCardAsync(CompanySavedCard savedCard)
    {
        var existing = await GetSavedCardAsync(savedCard.CompanyId);
        if (existing == null)
        {
            _context.CompanySavedCards.Add(savedCard);
            try
            {
                await _context.SaveChangesOrUniqueViolationAsync();
                return savedCard;
            }
            catch (UniqueConstraintViolationException)
            {
                // Outra requisição salvou ao mesmo tempo: substitui o dela (fora de transação a conexão segue válida).
                _context.Entry(savedCard).State = EntityState.Detached;
                existing = await GetSavedCardAsync(savedCard.CompanyId);
                if (existing == null)
                    throw;
            }
        }

        if (!ReferenceEquals(existing, savedCard))
        {
            existing.ProviderCustomerId = savedCard.ProviderCustomerId;
            existing.TokenEncrypted = savedCard.TokenEncrypted;
            existing.Brand = savedCard.Brand;
            existing.Last4 = savedCard.Last4;
            existing.SavedByUserId = savedCard.SavedByUserId;
            existing.SourcePaymentId = savedCard.SourcePaymentId;
            existing.UpdatedAt = savedCard.UpdatedAt;
        }

        await _context.SaveChangesAsync();
        return existing;
    }

    public async Task<bool> DeleteSavedCardAsync(long companyId)
    {
        var existing = await GetSavedCardAsync(companyId);
        if (existing == null)
            return false;
        _context.CompanySavedCards.Remove(existing);
        await _context.SaveChangesAsync();
        return true;
    }

    // ---------- Conciliação (008, R-05) ----------

    public async Task<PaymentReconciliationRun?> TryStartDailyRunAsync(DateOnly runDate, DateTime startedAt)
    {
        if (await _context.PaymentReconciliationRuns.AnyAsync(r => r.Kind == PaymentReconciliationRunKind.Daily && r.RunDate == runDate))
            return null;

        var run = new PaymentReconciliationRun
        {
            Kind = PaymentReconciliationRunKind.Daily,
            RunDate = runDate,
            StartedAt = startedAt
        };
        _context.PaymentReconciliationRuns.Add(run);
        try
        {
            // Chamado fora de transação: a violação do índice único parcial só significa "outra réplica já começou".
            await _context.SaveChangesOrUniqueViolationAsync();
            return run;
        }
        catch (UniqueConstraintViolationException)
        {
            _context.Entry(run).State = EntityState.Detached;
            return null;
        }
    }

    public async Task<PaymentReconciliationRun> SaveReconciliationRunAsync(PaymentReconciliationRun run)
    {
        if (run.PaymentReconciliationRunId == 0)
            _context.PaymentReconciliationRuns.Add(run);
        else if (_context.Entry(run).State == EntityState.Detached)
            _context.PaymentReconciliationRuns.Update(run);
        await _context.SaveChangesAsync();
        return run;
    }

    public async Task<int> DeleteFrequentRunsBeforeAsync(DateTime startedBefore)
    {
        var old = _context.PaymentReconciliationRuns
            .Where(r => r.Kind == PaymentReconciliationRunKind.Frequent && r.StartedAt < startedBefore);
        if (!_context.Database.IsRelational())
        {
            var rows = await old.ToListAsync();
            _context.PaymentReconciliationRuns.RemoveRange(rows);
            await _context.SaveChangesAsync();
            return rows.Count;
        }

        return await old.ExecuteDeleteAsync();
    }

    // ---------- Bloqueio ----------

    public Task<bool> IsCompanyBlockedAsync(long companyId) =>
        _context.CompanySubscriptions.AnyAsync(s => s.CompanyId == companyId && s.BlockedAt != null);

    private void Detach(Func<Payment, bool> predicate)
    {
        foreach (var tracked in _context.ChangeTracker.Entries<Payment>().Where(e => predicate(e.Entity)).ToList())
            tracked.State = EntityState.Detached;
    }
}
