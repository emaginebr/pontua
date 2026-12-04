namespace Pontua.Domain.Models;

/// <summary>Convite reutilizável por link (R-13) até <see cref="MaxUses"/> aceites (R-05 da 004).</summary>
public class Invitation
{
    public long InvitationId { get; set; }
    public long CompanyId { get; set; }
    public long PositionId { get; set; }

    /// <summary>Equipe em que o membro entra ao aceitar (nula = convite sem equipe).</summary>
    public long? TeamId { get; set; }

    /// <summary>32 bytes aleatórios em base64url (43 caracteres).</summary>
    public string Token { get; set; } = string.Empty;

    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public int AcceptedCount { get; set; }

    /// <summary>Número de pessoas que podem usar o convite (1–500, padrão 1; R-05 da 004).</summary>
    public int MaxUses { get; set; } = 1;

    /// <summary>Vagas ainda não usadas (reservadas enquanto o convite estiver ativo).</summary>
    public int RemainingUses => Math.Max(0, MaxUses - AcceptedCount);

    /// <summary>Todas as vagas foram usadas (status <c>used</c>).</summary>
    public bool IsExhausted => AcceptedCount >= MaxUses;

    /// <summary>007 (R-09): email do convidado (minúsculas), opcional.</summary>
    public string? InviteeEmail { get; set; }

    /// <summary>007 (R-09): último envio do email do convite (reenvio ≥ 60 s).</summary>
    public DateTime? EmailSentAt { get; set; }

    public long CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
}
