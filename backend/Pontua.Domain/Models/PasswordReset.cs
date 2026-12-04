namespace Pontua.Domain.Models;

/// <summary>Pedido de redefinição de senha (007, R-06): token de 32 bytes guardado só como SHA-256 (hex), uso único, 1 h.</summary>
public class PasswordReset
{
    public long PasswordResetId { get; set; }
    public long UserId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
    public DateTime? SupersededAt { get; set; }
    public DateTime CreatedAt { get; set; }

    public bool IsUsableAt(DateTime now) => UsedAt == null && SupersededAt == null && ExpiresAt > now;
}
