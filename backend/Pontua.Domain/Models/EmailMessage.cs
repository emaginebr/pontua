using Pontua.Domain.Enums;

namespace Pontua.Domain.Models;

/// <summary>
/// Email no outbox / registro de envio (007, R-03). <see cref="Payload"/> (JSON com os valores do template) é nulo
/// para tipos com segredo. <see cref="LastError"/> guarda só a categoria do erro, sem dados pessoais.
/// </summary>
public class EmailMessage
{
    public const int MAX_ATTEMPTS = 5;

    public long EmailMessageId { get; set; }
    public EmailType Type { get; set; }
    public string ToEmail { get; set; } = string.Empty;
    public string? ToName { get; set; }

    /// <summary>JSON (<c>jsonb</c>) com os valores do template; nulo para código/redefinição.</summary>
    public string? Payload { get; set; }

    public EmailStatus Status { get; set; } = EmailStatus.Pending;
    public int Attempts { get; set; }

    /// <summary>Próxima tentativa (<c>Pending</c>) ou fim da reserva do dispatcher (<c>Sending</c>).</summary>
    public DateTime NextAttemptAt { get; set; }

    public string? ProviderMessageId { get; set; }
    public string? LastError { get; set; }
    public long? CompanyId { get; set; }
    public long? UserId { get; set; }

    /// <summary>Evita duplicados (ex.: <c>account-created:{userId}</c>, <c>plan:{planChangeId}</c>).</summary>
    public string? DedupeKey { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? SentAt { get; set; }
}
