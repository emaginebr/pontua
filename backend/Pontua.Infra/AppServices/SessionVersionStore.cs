using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Pontua.Infra.Context;
using Pontua.Infra.Interfaces.AppServices;

namespace Pontua.Infra.AppServices;

/// <summary>
/// <see cref="ISessionVersionStore"/> com <see cref="IMemoryCache"/> (60 s por usuário; 007 R-06): no caso comum, a
/// validação do JWT não consulta o banco.
/// </summary>
public class SessionVersionStore : ISessionVersionStore
{
    public static readonly TimeSpan CACHE_DURATION = TimeSpan.FromSeconds(60);

    private readonly IMemoryCache _cache;
    private readonly PontuaContext _context;

    public SessionVersionStore(IMemoryCache cache, PontuaContext context)
    {
        _cache = cache;
        _context = context;
    }

    public async Task<int?> GetAsync(long userId, CancellationToken cancellationToken = default)
    {
        var key = CacheKey(userId);
        if (_cache.TryGetValue(key, out int cached))
            return cached;

        var versions = await _context.Users.AsNoTracking()
            .Where(u => u.UserId == userId)
            .Select(u => u.SessionVersion)
            .Take(1)
            .ToListAsync(cancellationToken);
        if (versions.Count == 0)
            return null;

        _cache.Set(key, versions[0], CACHE_DURATION);
        return versions[0];
    }

    public void Invalidate(long userId) => _cache.Remove(CacheKey(userId));

    private static string CacheKey(long userId) => $"pontua:session-version:{userId}";
}
