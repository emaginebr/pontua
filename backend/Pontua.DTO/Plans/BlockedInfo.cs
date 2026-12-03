using System.Text.Json.Serialization;

namespace Pontua.DTO.Plans;

/// <summary>Bloqueio por falta de pagamento (R-06): desde quando (fuso da empresa) e a cobrança que o causou.</summary>
public class BlockedInfo
{
    [JsonPropertyName("since")]
    public DateOnly Since { get; set; }

    [JsonPropertyName("paymentId")]
    public long? PaymentId { get; set; }
}
