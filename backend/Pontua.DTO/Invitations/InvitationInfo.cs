using System.Text.Json.Serialization;
using Pontua.DTO.Positions;
using Pontua.DTO.Teams;

namespace Pontua.DTO.Invitations;

/// <summary>Convite na visão do responsável ou do gerente da equipe, com o link pronto para copiar.</summary>
public class InvitationInfo
{
    [JsonPropertyName("invitationId")]
    public long InvitationId { get; set; }

    [JsonPropertyName("position")]
    public PositionRef Position { get; set; } = new();

    /// <summary>Equipe do convite (nula = convite sem equipe ou equipe excluída).</summary>
    [JsonPropertyName("team")]
    public TeamRef? Team { get; set; }

    [JsonPropertyName("token")]
    public string Token { get; set; } = string.Empty;

    /// <summary><c>{App:FrontendBaseUrl}/convite/{token}</c>.</summary>
    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    /// <summary><c>active</c>, <c>used</c> (esgotado), <c>expired</c> ou <c>revoked</c>.</summary>
    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("expiresAt")]
    public DateTime ExpiresAt { get; set; }

    [JsonPropertyName("acceptedCount")]
    public int AcceptedCount { get; set; }

    /// <summary>Número de pessoas que podem usar o convite (1–500).</summary>
    [JsonPropertyName("maxUses")]
    public int MaxUses { get; set; }

    /// <summary>Nome de quem gerou o convite.</summary>
    [JsonPropertyName("createdBy")]
    public string CreatedBy { get; set; } = string.Empty;

    [JsonPropertyName("createdAt")]
    public DateTime CreatedAt { get; set; }

    /// <summary>007 (R-09): email do convidado (nulo = convite só por link).</summary>
    [JsonPropertyName("inviteeEmail")]
    public string? InviteeEmail { get; set; }

    /// <summary>007 (R-09): último envio do email do convite (UTC; reenvio ≥ 60 s).</summary>
    [JsonPropertyName("emailSentAt")]
    public DateTime? EmailSentAt { get; set; }
}
