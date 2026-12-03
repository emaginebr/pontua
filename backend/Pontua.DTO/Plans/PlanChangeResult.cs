using System.Text.Json.Serialization;
using Pontua.DTO.Billing;

namespace Pontua.DTO.Plans;

/// <summary>
/// Resultado da troca: <c>applied</c> (vale já), <c>scheduled</c> (vale no fim do período) ou <c>pending</c> (005:
/// aguardando o pagamento de <see cref="Payment"/>; a API responde 202).
/// </summary>
public class PlanChangeResult
{
    [JsonPropertyName("result")]
    public string Result { get; set; } = string.Empty;

    /// <summary>Cobrança aguardando pagamento (só em <c>pending</c>); omitida nos demais.</summary>
    [JsonPropertyName("payment")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PaymentInfo? Payment { get; set; }

    [JsonPropertyName("overview")]
    public PlanOverview Overview { get; set; } = new();
}
