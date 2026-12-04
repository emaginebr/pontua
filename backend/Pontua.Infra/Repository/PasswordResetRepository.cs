using Microsoft.EntityFrameworkCore;
using Pontua.Domain.Models;
using Pontua.Infra.Context;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Infra.Repository;

public class PasswordResetRepository : IPasswordResetRepository<PasswordReset>
{
    private readonly PontuaContext _context;

    public PasswordResetRepository(PontuaContext context)
    {
        _context = context;
    }

    public async Task<PasswordReset> InsertAsync(PasswordReset reset)
    {
        _context.PasswordResets.Add(reset);
        await _context.SaveChangesAsync();
        return reset;
    }

    public async Task<PasswordReset> UpdateAsync(PasswordReset reset)
    {
        if (_context.Entry(reset).State == EntityState.Detached)
            _context.PasswordResets.Update(reset);
        await _context.SaveChangesAsync();
        return reset;
    }

    public Task<PasswordReset?> GetByTokenHashAsync(string tokenHash) =>
        _context.PasswordResets.FirstOrDefaultAsync(r => r.TokenHash == tokenHash);

    public Task<int> CountSinceAsync(long userId, DateTime since) =>
        _context.PasswordResets.CountAsync(r => r.UserId == userId && r.CreatedAt >= since);

    public async Task<bool> TryMarkUsedAsync(long passwordResetId, DateTime now) =>
        await _context.PasswordResets
            .Where(r => r.PasswordResetId == passwordResetId && r.UsedAt == null && r.SupersededAt == null && r.ExpiresAt > now)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.UsedAt, now)) == 1;

    public Task<int> SupersedeOpenAsync(long userId, DateTime now) =>
        _context.PasswordResets
            .Where(r => r.UserId == userId && r.UsedAt == null && r.SupersededAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.SupersededAt, now));
}
