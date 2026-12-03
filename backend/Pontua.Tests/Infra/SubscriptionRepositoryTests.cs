using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Pontua.Domain.Enums;
using Pontua.Domain.Models;
using Pontua.Infra.Context;
using Pontua.Infra.Repository;

namespace Pontua.Tests.Infra;

/// <summary>Contagens de uso do plano (R-06) sobre o EF InMemory. A trava (FOR UPDATE) é coberta no teste de integração.</summary>
public class SubscriptionRepositoryTests
{
    private const long COMPANY = 1;
    private const long OTHER_COMPANY = 2;
    private static readonly DateTime NOW = new(2026, 12, 2, 15, 0, 0, DateTimeKind.Utc);

    private readonly PontuaContext _context;
    private readonly SubscriptionRepository _sut;

    public SubscriptionRepositoryTests()
    {
        var options = new DbContextOptionsBuilder<PontuaContext>()
            .UseInMemoryDatabase($"subscriptions-{Guid.NewGuid():N}")
            .Options;
        _context = new PontuaContext(options);
        _sut = new SubscriptionRepository(_context);
    }

    [Fact]
    public async Task CountActiveMembersAsync_ShouldIgnoreDeactivatedMembersAndOtherCompanies()
    {
        _context.Members.AddRange(
            new Member { MemberId = 1, CompanyId = COMPANY, UserId = 1, Status = MemberStatus.Active },
            new Member { MemberId = 2, CompanyId = COMPANY, UserId = 2, Status = MemberStatus.Active },
            new Member { MemberId = 3, CompanyId = COMPANY, UserId = 3, Status = MemberStatus.Inactive },
            new Member { MemberId = 4, CompanyId = OTHER_COMPANY, UserId = 1, Status = MemberStatus.Active });
        await _context.SaveChangesAsync();

        (await _sut.CountActiveMembersAsync(COMPANY)).Should().Be(2);
    }

    [Fact]
    public async Task CountActiveTeamsAsync_ShouldIgnoreDeletedTeams()
    {
        _context.Teams.AddRange(
            new Team { TeamId = 1, CompanyId = COMPANY, Name = "Suporte" },
            new Team { TeamId = 2, CompanyId = COMPANY, Name = "Vendas", DeletedAt = NOW.AddDays(-1) },
            new Team { TeamId = 3, CompanyId = OTHER_COMPANY, Name = "Caixa" });
        await _context.SaveChangesAsync();

        (await _sut.CountActiveTeamsAsync(COMPANY)).Should().Be(1);
    }

    [Fact]
    public async Task CountActivePositionsAsync_ShouldIgnoreArchivedPositionsAndOtherCompanies()
    {
        _context.Positions.AddRange(
            new Position { PositionId = 1, CompanyId = COMPANY, Name = "Atendente" },
            new Position { PositionId = 2, CompanyId = COMPANY, Name = "Diretoria" },
            new Position { PositionId = 3, CompanyId = COMPANY, Name = "Antigo", ArchivedAt = NOW.AddDays(-1) },
            new Position { PositionId = 4, CompanyId = OTHER_COMPANY, Name = "Caixa" });
        await _context.SaveChangesAsync();

        (await _sut.CountActivePositionsAsync(COMPANY)).Should().Be(2);
    }

    [Fact]
    public async Task SumReservedSeatsAsync_ShouldSumRemainingUsesOfActiveInvitationsOnly()
    {
        _context.Invitations.AddRange(
            Invitation(1, maxUses: 5, accepted: 2),                                  // 3 vagas
            Invitation(2, maxUses: 1),                                               // 1 vaga
            Invitation(3, maxUses: 4, accepted: 4),                                  // esgotado
            Invitation(4, maxUses: 3, revokedAt: NOW.AddDays(-1)),                   // revogado
            Invitation(5, maxUses: 3, expiresAt: NOW),                               // expirado (expires_at ≤ agora)
            Invitation(6, maxUses: 9, companyId: OTHER_COMPANY));
        await _context.SaveChangesAsync();

        (await _sut.SumReservedSeatsAsync(COMPANY, NOW)).Should().Be(4);
        (await _sut.SumReservedSeatsAsync(COMPANY, NOW, excludeInvitationId: 1)).Should().Be(1);
        (await _sut.SumReservedSeatsAsync(OTHER_COMPANY + 10, NOW)).Should().Be(0);
    }

    [Fact]
    public async Task ListChangesAsync_ShouldReturnMostRecentFirst_LimitedToTake()
    {
        for (var i = 0; i < 5; i++)
            await _sut.InsertChangeAsync(new PlanChange
            {
                CompanyId = COMPANY, Kind = PlanChangeKind.Renewal, ToPlan = PlanCode.Team, CreatedAt = NOW.AddDays(i)
            });

        var changes = await _sut.ListChangesAsync(COMPANY, 3);

        changes.Select(c => c.CreatedAt).Should().Equal(NOW.AddDays(4), NOW.AddDays(3), NOW.AddDays(2));
    }

    [Fact]
    public async Task ListChangesAsync_ShouldRoundTripEffectiveAt()
    {
        var effectiveAt = NOW.AddMonths(1);
        await _sut.InsertChangeAsync(new PlanChange
        {
            CompanyId = COMPANY, Kind = PlanChangeKind.DowngradeScheduled, ToPlan = PlanCode.Free, CreatedAt = NOW,
            EffectiveAt = effectiveAt
        });

        (await _sut.ListChangesAsync(COMPANY, 10)).Single().EffectiveAt.Should().Be(effectiveAt);
    }

    [Fact]
    public async Task GetForUpdateAsync_ShouldRequireATransaction()
    {
        var act = () => _sut.GetForUpdateAsync(COMPANY);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    private static Invitation Invitation(
        long id, int maxUses, int accepted = 0, DateTime? revokedAt = null, DateTime? expiresAt = null, long companyId = COMPANY) => new()
    {
        InvitationId = id,
        CompanyId = companyId,
        PositionId = 1,
        Token = $"token-{id}",
        MaxUses = maxUses,
        AcceptedCount = accepted,
        RevokedAt = revokedAt,
        ExpiresAt = expiresAt ?? NOW.AddDays(7),
        CreatedByUserId = 1,
        CreatedAt = NOW
    };
}
