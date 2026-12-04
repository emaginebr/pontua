using System.Text.Json.Serialization;

namespace Pontua.DTO.Auth;

/// <summary>Pedido de recuperação de senha (<c>POST /api/auth/password/forgot</c>, anônimo).</summary>
public class PasswordForgotInfo
{
    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;
}
