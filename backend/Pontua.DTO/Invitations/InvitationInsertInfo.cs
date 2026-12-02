using System.Text.Json.Serialization;

namespace Pontua.DTO.Invitations;

/// <summary>
/// Criação de convite (<c>POST .../invitations</c>): o responsável, com ou sem equipe; o gerente, só com
/// <see cref="TeamId"/> de uma equipe que gerencia.
/// </summary>
public class InvitationInsertInfo
{
    public const int DEFAULT_EXPIRES_IN_DAYS = 7;
    public const int MIN_EXPIRES_IN_DAYS = 1;
    public const int MAX_EXPIRES_IN_DAYS = 30;

    [JsonPropertyName("positionId")]
    public long? PositionId { get; set; }

    /// <summary>Equipe em que o membro entra ao aceitar (opcional para o responsável, obrigatória para o gerente).</summary>
    [JsonPropertyName("teamId")]
    public long? TeamId { get; set; }

    /// <summary>Validade em dias (1–30, padrão 7).</summary>
    [JsonPropertyName("expiresInDays")]
    public int? ExpiresInDays { get; set; }
}
