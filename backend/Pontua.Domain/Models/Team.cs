namespace Pontua.Domain.Models;

/// <summary>Equipe da empresa (feature 003, R-04). Exclusão lógica: <see cref="DeletedAt"/> preenchido.</summary>
public class Team
{
    public const int NAME_MAX_LENGTH = 80;

    public long TeamId { get; set; }
    public long CompanyId { get; set; }
    public string Name { get; set; } = string.Empty;
    public long CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? DeletedAt { get; set; }
    public long? DeletedByUserId { get; set; }

    /// <summary>Região da equipe (014), usada pelos feriados regionais; nula = sem região.</summary>
    public long? RegionId { get; set; }

    public bool IsDeleted => DeletedAt != null;

    /// <summary>Exclusão lógica (irreversível). Idempotente.</summary>
    public void Delete(long userId, DateTime utcNow)
    {
        if (IsDeleted)
            return;
        DeletedAt = utcNow;
        DeletedByUserId = userId;
        UpdatedAt = utcNow;
    }
}
