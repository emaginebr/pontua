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
    public const int DEFAULT_MAX_USES = 1;
    public const int MIN_MAX_USES = 1;
    public const int MAX_MAX_USES = 500;

    [JsonPropertyName("positionId")]
    public long? PositionId { get; set; }

    /// <summary>Equipe em que o membro entra ao aceitar (opcional para o responsável, obrigatória para o gerente).</summary>
    [JsonPropertyName("teamId")]
    public long? TeamId { get; set; }

    /// <summary>Validade em dias (1–30, padrão 7).</summary>
    [JsonPropertyName("expiresInDays")]
    public int? ExpiresInDays { get; set; }

    /// <summary>Quantas pessoas podem usar o convite (1–500, padrão 1). As vagas não usadas contam no limite do plano.</summary>
    [JsonPropertyName("maxUses")]
    public int? MaxUses { get; set; }

    /// <summary>
    /// 007 (R-09): email do convidado (opcional, ≤ 254, normalizado em minúsculas). Com email, o Pontua envia o convite
    /// (outbox <c>invitation</c>); sem email, continua só o link copiável.
    /// </summary>
    [JsonPropertyName("inviteeEmail")]
    public string? InviteeEmail { get; set; }
}
