using Microsoft.EntityFrameworkCore;
using Pontua.Domain.Models;
using Pontua.Infra.Context;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Infra.Repository;

public class EmailVerificationRepository : IEmailVerificationRepository<EmailVerification>
{
    private readonly PontuaContext _context;

    public EmailVerificationRepository(PontuaContext context)
    {
        _context = context;
    }

    public async Task<EmailVerification> InsertAsync(EmailVerification verification)
    {
        _context.EmailVerifications.Add(verification);
        await _context.SaveChangesAsync();
        return verification;
    }

    public async Task<EmailVerification> UpdateAsync(EmailVerification verification)
    {
        if (_context.Entry(verification).State == EntityState.Detached)
            _context.EmailVerifications.Update(verification);
        await _context.SaveChangesAsync();
        return verification;
    }

    public Task<EmailVerification?> GetCurrentAsync(long userId) =>
        _context.EmailVerifications
            .Where(v => v.UserId == userId && v.ConsumedAt == null && v.SupersededAt == null)
            .OrderByDescending(v => v.CreatedAt).ThenByDescending(v => v.EmailVerificationId)
            .FirstOrDefaultAsync();

    public Task<EmailVerification?> GetLatestAsync(long userId) =>
        _context.EmailVerifications.AsNoTracking()
            .Where(v => v.UserId == userId)
            .OrderByDescending(v => v.CreatedAt).ThenByDescending(v => v.EmailVerificationId)
            .FirstOrDefaultAsync();

    public Task<int> CountSinceAsync(long userId, DateTime since) =>
        _context.EmailVerifications.CountAsync(v => v.UserId == userId && v.CreatedAt >= since);

    public async Task<DateTime?> GetOldestCreatedSinceAsync(long userId, DateTime since) =>
        await _context.EmailVerifications
            .Where(v => v.UserId == userId && v.CreatedAt >= since)
            .OrderBy(v => v.CreatedAt)
            .Select(v => (DateTime?)v.CreatedAt)
            .FirstOrDefaultAsync();

    public Task<int> SupersedeOpenAsync(long userId, DateTime now) =>
        _context.EmailVerifications
            .Where(v => v.UserId == userId && v.ConsumedAt == null && v.SupersededAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.SupersededAt, now));
}
