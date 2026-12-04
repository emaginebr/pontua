using Microsoft.EntityFrameworkCore;
using Pontua.Domain.Enums;
using Pontua.Domain.Models;
using Pontua.Infra.Context;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Infra.Repository;

/// <summary>
/// Dados de cobrança, cobranças e avisos do provedor (005). Leituras "para alteração" descartam a cópia rastreada e
/// relêem do banco (o chamador já travou a assinatura, R-04), no mesmo padrão do <see cref="SubscriptionRepository"/>.
/// </summary>
public class BillingRepository : IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent>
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

    public async Task UpdateEventAsync(PaymentWebhookEvent webhookEvent)
    {
        if (_context.Entry(webhookEvent).State == EntityState.Detached)
            _context.PaymentWebhookEvents.Update(webhookEvent);
        await _context.SaveChangesAsync();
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
