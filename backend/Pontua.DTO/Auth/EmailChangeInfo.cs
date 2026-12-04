using System.Text.Json.Serialization;

namespace Pontua.DTO.Auth;

/// <summary>Correção do email antes de validá-lo (<c>PUT /api/auth/email-verification/email</c>, FR-015).</summary>
public class EmailChangeInfo
{
    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;
}
