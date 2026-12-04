using System.Security.Claims;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using Pontua.Application;
using Pontua.Domain.Models;
using Pontua.Infra.AppServices;
using Pontua.Infra.Context;
using Pontua.Infra.Interfaces.AppServices;

namespace Pontua.Tests.API;

/// <summary>
/// "Encerrar sessões" (007, R-06 / T010): o <c>OnTokenValidated</c> compara a claim <c>sv</c> com
/// <c>users.session_version</c>, lida de um cache de 60 s por usuário (invalidável).
/// </summary>
public class SessionVersionTests
{
    private static ClaimsPrincipal Principal(string? sub, string? sv)
    {
        var claims = new List<Claim>();
        if (sub != null) claims.Add(new Claim("sub", sub));
        if (sv != null) claims.Add(new Claim("sv", sv));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer"));
    }

    private static ISessionVersionStore Store(int? version)
    {
        var store = new Mock<ISessionVersionStore>();
        store.Setup(s => s.GetAsync(42, It.IsAny<CancellationToken>())).ReturnsAsync(version);
        return store.Object;
    }

    [Theory]
    [InlineData("2", 2, true)]
    [InlineData("1", 2, false)]   // senha trocada/redefinida depois da emissão
    [InlineData(null, 1, true)]   // token anterior à 007, conta nunca redefiniu
    [InlineData(null, 2, false)]  // token anterior à 007, sessão encerrada
    [InlineData("abc", 1, false)]
    public async Task IsSessionCurrent_ShouldCompareTheClaimWithTheCurrentVersion(string? sv, int current, bool expected) =>
        (await Startup.IsSessionCurrentAsync(Principal("42", sv), Store(current))).Should().Be(expected);

    [Fact]
    public async Task IsSessionCurrent_DeletedUser_ShouldBeRejected() =>
        (await Startup.IsSessionCurrentAsync(Principal("42", "1"), Store(null))).Should().BeFalse();

    [Fact]
    public async Task IsSessionCurrent_WithoutSubject_ShouldBeRejected() =>
        (await Startup.IsSessionCurrentAsync(Principal(null, "1"), Store(1))).Should().BeFalse();

    [Fact]
    public async Task GeneratedToken_ShouldBeAcceptedUntilTheVersionChanges()
    {
        var user = new User { UserId = 42, Name = "Ana", Email = "ana@ex.com", SessionVersion = 5 };
        var principal = await EmailVerificationFilterTests.ValidateAsync(EmailVerificationFilterTests.Tokens().Generate(user).Token);

        (await Startup.IsSessionCurrentAsync(principal, Store(5))).Should().BeTrue();
        (await Startup.IsSessionCurrentAsync(principal, Store(6))).Should().BeFalse();
    }

    [Fact]
    public async Task Store_ShouldCacheTheVersion_UntilInvalidated()
    {
        var options = new DbContextOptionsBuilder<PontuaContext>().UseInMemoryDatabase($"sv-{Guid.NewGuid():N}").Options;
        await using var context = new PontuaContext(options);
        var user = new User { UserId = 42, Name = "Ana", Email = "ana@ex.com", SessionVersion = 1 };
        context.Users.Add(user);
        await context.SaveChangesAsync();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var store = new SessionVersionStore(cache, context);

        (await store.GetAsync(42)).Should().Be(1);
        user.SessionVersion = 2;
        await context.SaveChangesAsync();
        (await store.GetAsync(42)).Should().Be(1, "dentro dos 60 s vale o cache");

        store.Invalidate(42);
        (await store.GetAsync(42)).Should().Be(2);
        (await store.GetAsync(999)).Should().BeNull();
        SessionVersionStore.CACHE_DURATION.Should().Be(TimeSpan.FromSeconds(60));
    }
}
