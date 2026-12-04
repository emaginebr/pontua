using System.Text.Json.Serialization;

namespace Pontua.DTO.Auth;

/// <summary>Dados públicos da conta (nunca inclui o hash da senha).</summary>
public class UserInfo
{
    [JsonPropertyName("userId")]
    public long UserId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    [JsonPropertyName("hasPassword")]
    public bool HasPassword { get; set; }

    [JsonPropertyName("hasGoogle")]
    public bool HasGoogle { get; set; }

    /// <summary>007: email validado (código, link de redefinição, convite com o mesmo email ou conta Google).</summary>
    [JsonPropertyName("emailVerified")]
    public bool EmailVerified { get; set; }

    /// <summary>007: a conta precisa validar o email para usar o app (só cadastros desta feature; contas antigas: false).</summary>
    [JsonPropertyName("emailVerificationRequired")]
    public bool EmailVerificationRequired { get; set; }

    /// <summary>007 (R-08): estado do assistente de cadastro.</summary>
    [JsonPropertyName("onboarding")]
    public OnboardingInfo Onboarding { get; set; } = new();

    /// <summary>
    /// Só na resposta do cadastro: o código de verificação foi enviado (<c>false</c> = provedor falhou; a tela oferece
    /// reenviar). Omitido nas demais respostas.
    /// </summary>
    [JsonPropertyName("verificationEmailSent")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? VerificationEmailSent { get; set; }
}
