using System.Text.Json.Serialization;

namespace Pontua.DTO.Auth;

/// <summary>Código enviado (<c>202</c> de <c>email-verification/send</c> e <c>email-verification/email</c>).</summary>
public class EmailVerificationSentInfo
{
    /// <summary>Segundos até poder pedir outro código (60).</summary>
    [JsonPropertyName("resendAvailableInSeconds")]
    public int ResendAvailableInSeconds { get; set; }

    /// <summary>Email de destino mascarado (<c>a***@ex.com</c>).</summary>
    [JsonPropertyName("sentTo")]
    public string SentTo { get; set; } = string.Empty;
}
