namespace Pontua.Domain.Models;

/// <summary>Gerente de uma equipe (R-04). Remoção lógica: <see cref="RemovedAt"/> preenchido.</summary>
public class TeamManager
{
    public long TeamManagerId { get; set; }
    public long TeamId { get; set; }
    public long MemberId { get; set; }
    public DateTime AssignedAt { get; set; }
    public long AssignedByUserId { get; set; }
    public DateTime? RemovedAt { get; set; }
    public long? RemovedByUserId { get; set; }

    public Team? Team { get; set; }

    public bool IsActive => RemovedAt == null;

    /// <summary>Encerra a gerência (FR-017: quem e quando). Idempotente.</summary>
    public void Remove(long userId, DateTime utcNow)
    {
        if (!IsActive)
            return;
        RemovedAt = utcNow;
        RemovedByUserId = userId;
    }
}
