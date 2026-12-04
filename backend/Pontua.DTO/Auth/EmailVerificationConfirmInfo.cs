using System.Text.Json.Serialization;

namespace Pontua.DTO.Auth;

/// <summary>Código de 6 dígitos recebido por email (<c>POST /api/auth/email-verification/confirm</c>).</summary>
public class EmailVerificationConfirmInfo
{
    [JsonPropertyName("code")]
    public string Code { get; set; } = string.Empty;
}
