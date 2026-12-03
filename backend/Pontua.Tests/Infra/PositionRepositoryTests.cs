using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Pontua.Domain.Models;
using Pontua.Infra.Context;
using Pontua.Infra.Repository;

namespace Pontua.Tests.Infra;

/// <summary>Consultas e exclusão de cargos (004 › R-12) sobre o EF InMemory.</summary>
public class PositionRepositoryTests
{
    private const long COMPANY = 1;
    private static readonly DateTime NOW = new(2026, 12, 2, 15, 0, 0, DateTimeKind.Utc);

    private readonly PontuaContext _context;
    private readonly PositionRepository _sut;

    public PositionRepositoryTests()
    {
        var options = new DbContextOptionsBuilder<PontuaContext>()
            .UseInMemoryDatabase($"positions-{Guid.NewGuid():N}")
            .Options;
        _context = new PontuaContext(options);
        _sut = new PositionRepository(_context);

        _context.Positions.AddRange(
            new Position { PositionId = 1, CompanyId = COMPANY, Name = "Atendente" },
            new Position { PositionId = 2, CompanyId = COMPANY, Name = "Antigo", ArchivedAt = NOW },
            new Position { PositionId = 3, CompanyId = COMPANY, Name = "Sem uso" });
        _context.MemberPositions.AddRange(
            new MemberPosition { MemberPositionId = 1, MemberId = 10, PositionId = 1, EffectiveFrom = new DateOnly(2026, 1, 1) },
            new MemberPosition { MemberPositionId = 2, MemberId = 11, PositionId = 1, EffectiveFrom = new DateOnly(2026, 2, 1) },
            new MemberPosition { MemberPositionId = 3, MemberId = 12, PositionId = 2, EffectiveFrom = new DateOnly(2026, 1, 1) });
        _context.Invitations.AddRange(
            new Invitation { InvitationId = 1, CompanyId = COMPANY, PositionId = 3, Token = "a", MaxUses = 2, ExpiresAt = NOW.AddDays(5) },
            new Invitation { InvitationId = 2, CompanyId = COMPANY, PositionId = 3, Token = "b", RevokedAt = NOW, ExpiresAt = NOW.AddDays(5) },
            new Invitation { InvitationId = 3, CompanyId = COMPANY, PositionId = 1, Token = "c", ExpiresAt = NOW.AddDays(5) });
        _context.SaveChanges();
    }

    [Fact]
    public async Task ListWithMemberHistoryAsync_ShouldReturnOnlyPositionsThatEverHadMembers()
    {
        (await _sut.ListWithMemberHistoryAsync(new long[] { 1, 2, 3 })).Should().BeEquivalentTo(new[] { 1L, 2L });
        (await _sut.ListWithMemberHistoryAsync(Array.Empty<long>())).Should().BeEmpty();
    }

    [Fact]
    public async Task HasMemberHistoryAsync_ShouldIgnoreInvitations()
    {
        (await _sut.HasMemberHistoryAsync(3)).Should().BeFalse("convites não geram histórico de pessoa");
        (await _sut.HasMemberHistoryAsync(2)).Should().BeTrue();
    }

    [Fact]
    public async Task DeleteAsync_ShouldRemoveThePositionAndAllItsInvitations()
    {
        await _sut.DeleteAsync(3);

        (await _context.Positions.AnyAsync(p => p.PositionId == 3)).Should().BeFalse();
        (await _context.Invitations.Select(i => i.InvitationId).ToListAsync()).Should().Equal(3);
    }

    [Fact]
    public async Task GetByNameAsync_ShouldFindArchivedPositionsIgnoringCase()
    {
        (await _sut.GetByNameAsync(COMPANY, " antigo "))!.PositionId.Should().Be(2);
        (await _sut.GetByNameAsync(COMPANY, "Caixa")).Should().BeNull();
    }
}
