using Pontua.Domain.Models;
using Pontua.DTO.Justifications;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>Justificativa de dia → <see cref="DayJustificationInfo"/> (contracts/api.md › 1). Puro: nomes vêm de fora.</summary>
public static class JustificationMapper
{
    public static DayJustificationInfo ToInfo(DayJustification justification, IReadOnlyDictionary<long, string> memberNames) => new()
    {
        JustificationId = justification.DayJustificationId,
        MemberId = justification.MemberId,
        Date = justification.WorkDate,
        Type = ApiText.Of(justification.Type),
        Status = ApiText.Of(justification.Status),
        Note = justification.Note,
        StartTime = justification.StartTime,
        EndTime = justification.EndTime,
        PartialMinutes = justification.PartialMinutes,
        CreatedBy = Ref(justification.CreatedByMemberId, memberNames),
        CreatedAt = justification.CreatedAt,
        ReviewedBy = justification.ReviewedByMemberId is { } reviewer ? Ref(reviewer, memberNames) : null,
        ReviewedAt = justification.ReviewedAt,
        ReviewNote = justification.ReviewNote
    };

    /// <summary>
    /// Justificativa exibida no dia (contracts/api.md › 4): a ativa ou, sem ativa, a última recusada — por
    /// <c>(memberId, date)</c>.
    /// </summary>
    public static Dictionary<(long MemberId, DateOnly Date), DayJustification> ForDays(
        IEnumerable<DayJustification> active, IEnumerable<DayJustification> latestRejected)
    {
        var result = latestRejected
            .GroupBy(j => (j.MemberId, j.WorkDate))
            .ToDictionary(g => g.Key, g => g.First());
        foreach (var justification in active.Where(j => j.IsActive))
            result[(justification.MemberId, justification.WorkDate)] = justification;
        return result;
    }

    /// <summary>Membros citados (autor e quem decidiu) para buscar os nomes de uma vez.</summary>
    public static IEnumerable<long> ReferencedMemberIds(IEnumerable<DayJustification> justifications) =>
        justifications
            .SelectMany(j => j.ReviewedByMemberId is { } r ? new[] { j.CreatedByMemberId, r } : new[] { j.CreatedByMemberId })
            .Distinct();

    /// <summary>Nomes (usuário) dos membros citados — uma consulta, só se houver algum.</summary>
    public static async Task<IReadOnlyDictionary<long, string>> MemberNamesAsync(
        IMemberRepository<Member, MemberPosition> memberRepository, long companyId, IEnumerable<DayJustification> justifications)
    {
        var ids = ReferencedMemberIds(justifications).ToHashSet();
        if (ids.Count == 0)
            return new Dictionary<long, string>();
        return (await memberRepository.ListByCompanyAsync(companyId))
            .Where(m => ids.Contains(m.MemberId))
            .ToDictionary(m => m.MemberId, m => m.User?.Name ?? string.Empty);
    }

    private static MemberRef Ref(long memberId, IReadOnlyDictionary<long, string> memberNames) => new()
    {
        MemberId = memberId,
        Name = memberNames.TryGetValue(memberId, out var name) ? name : string.Empty
    };
}
