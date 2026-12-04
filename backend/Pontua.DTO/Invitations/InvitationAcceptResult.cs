using System.Text.Json.Serialization;
using Pontua.DTO.Auth;
using Pontua.DTO.Companies;

namespace Pontua.DTO.Invitations;

/// <summary>
/// Resultado do aceite (<c>POST /api/invitations/{token}/accept</c>): a empresa (mesmos campos de
/// <see cref="CompanySummary"/>) e, 007 (R-09), <see cref="Auth"/> só quando o aceite validou o email da conta.
/// </summary>
public class InvitationAcceptResult : CompanySummary
{
    /// <summary>
    /// Token novo, sem a restrição de email não validado, presente somente quando o aceite marcou o email como
    /// validado (email da conta igual ao do convite); omitido nos demais casos.
    /// </summary>
    [JsonPropertyName("auth")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AuthResult? Auth { get; set; }
}
