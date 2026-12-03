namespace Pontua.Domain.Models;

/// <summary>
/// Cargo da empresa. Arquivado (<see cref="ArchivedAt"/> preenchido, 004 › R-11): fora do limite de cargos do plano e
/// das escolhas de cargo, somente leitura; o histórico (jornadas, vínculos e marcações) continua lendo o cargo.
/// </summary>
public class Position
{
    public long PositionId { get; set; }
    public long CompanyId { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>Quando foi arquivado (UTC); nulo = ativo.</summary>
    public DateTime? ArchivedAt { get; set; }

    public long? ArchivedByUserId { get; set; }

    public bool IsArchived => ArchivedAt != null;
}
