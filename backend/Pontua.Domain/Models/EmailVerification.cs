namespace Pontua.Domain.Models;

/// <summary>
/// Código de 6 dígitos enviado ao email (007, R-05). Só o HMAC-SHA256 (hex) do código é guardado. Ativo = não
/// consumido, não substituído, não expirado e com menos de <see cref="MAX_ATTEMPTS"/> tentativas erradas.
/// </summary>
public class EmailVerification
{
    public const int MAX_ATTEMPTS = 5;

    public long EmailVerificationId { get; set; }
    public long UserId { get; set; }

    /// <summary>Email para o qual o código foi enviado (minúsculas).</summary>
    public string Email { get; set; } = string.Empty;

    public string CodeHash { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public int Attempts { get; set; }
    public DateTime? ConsumedAt { get; set; }
    public DateTime? SupersededAt { get; set; }
    public DateTime CreatedAt { get; set; }

    public bool IsLocked => Attempts >= MAX_ATTEMPTS;

    public bool IsActiveAt(DateTime now) =>
        ConsumedAt == null && SupersededAt == null && !IsLocked && ExpiresAt > now;
}
