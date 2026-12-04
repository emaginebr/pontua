using System.Text.Json.Serialization;

namespace Pontua.DTO.Auth;

/// <summary>Nova senha pelo link de redefinição (<c>POST /api/auth/password/reset</c>, anônimo).</summary>
public class PasswordResetInfo
{
    /// <summary>Token do link (lido do fragmento <c>#token=…</c> pela página).</summary>
    [JsonPropertyName("token")]
    public string Token { get; set; } = string.Empty;

    [JsonPropertyName("password")]
    public string Password { get; set; } = string.Empty;

    [JsonPropertyName("passwordConfirmation")]
    public string PasswordConfirmation { get; set; } = string.Empty;
}
