namespace Pontua.Domain.Models;

/// <summary>Vínculo de colaborador com uma equipe (R-04). Remoção lógica: <see cref="RemovedAt"/> preenchido.</summary>
public class TeamMember
{
    public long TeamMemberId { get; set; }
    public long TeamId { get; set; }
    public long MemberId { get; set; }
    public DateTime AddedAt { get; set; }
    public long AddedByUserId { get; set; }
    public DateTime? RemovedAt { get; set; }
    public long? RemovedByUserId { get; set; }

    public Team? Team { get; set; }

    public bool IsActive => RemovedAt == null;

    /// <summary>Encerra o vínculo (FR-017: quem e quando). Idempotente.</summary>
    public void Remove(long userId, DateTime utcNow)
    {
        if (!IsActive)
            return;
        RemovedAt = utcNow;
        RemovedByUserId = userId;
    }
}
