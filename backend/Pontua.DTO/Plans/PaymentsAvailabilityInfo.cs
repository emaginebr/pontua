using System.Text.Json.Serialization;

namespace Pontua.DTO.Plans;

/// <summary><c>PlanOverview.payments</c> (008): o que o app pode oferecer no pagamento.</summary>
public class PaymentsAvailabilityInfo
{
    /// <summary>Falso com o pagamento desligado (<c>paymentMode = disabled</c>).</summary>
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; }

    /// <summary><c>pix</c>, <c>boleto</c>, <c>creditCard</c>.</summary>
    [JsonPropertyName("methods")]
    public List<string> Methods { get; set; } = new();

    /// <summary>Há chave de cifragem: a caixa "Salvar este cartão" aparece.</summary>
    [JsonPropertyName("savedCardEnabled")]
    public bool SavedCardEnabled { get; set; }

    [JsonPropertyName("minimumChargeCents")]
    public int MinimumChargeCents { get; set; }
}
