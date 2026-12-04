using System.Text.Json.Serialization;

namespace Pontua.DTO.Auth;

/// <summary>Cadastro por e-mail e senha (<c>POST /api/auth/register</c>).</summary>
public class RegisterInfo
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    [JsonPropertyName("password")]
    public string Password { get; set; } = string.Empty;

    /// <summary>007 (FR-007): obrigatória e igual a <see cref="Password"/>.</summary>
    [JsonPropertyName("passwordConfirmation")]
    public string PasswordConfirmation { get; set; } = string.Empty;

    /// <summary>
    /// 007 (R-09): token do convite quando o cadastro começa pelo link. Convite ativo → sem assistente de empresa; com o
    /// mesmo email do convite, o email já conta como validado.
    /// </summary>
    [JsonPropertyName("invitationToken")]
    public string? InvitationToken { get; set; }
}
