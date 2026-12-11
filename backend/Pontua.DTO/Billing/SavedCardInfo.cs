using System.Text.Json.Serialization;

namespace Pontua.DTO.Billing;

/// <summary><c>GET companies/{id}/saved-card</c> (008, R-10): cartão salvo da empresa, sem token.</summary>
public class SavedCardInfo
{
    [JsonPropertyName("brand")]
    public string Brand { get; set; } = string.Empty;

    [JsonPropertyName("last4")]
    public string Last4 { get; set; } = string.Empty;

    /// <summary>Dia em que foi salvo (ou substituído), no fuso da empresa.</summary>
    [JsonPropertyName("savedAt")]
    public DateOnly SavedAt { get; set; }
}
