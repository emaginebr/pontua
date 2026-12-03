using System.Text.Json.Serialization;

namespace Pontua.DTO.Plans;

/// <summary>Troca para baixo agendada para o fim do período (FR-017).</summary>
public class ScheduledChangeInfo
{
    [JsonPropertyName("plan")]
    public string Plan { get; set; } = string.Empty;

    /// <summary><c>monthly</c>, <c>yearly</c> ou nulo (destino Grátis).</summary>
    [JsonPropertyName("billingPeriod")]
    public string? BillingPeriod { get; set; }

    /// <summary>Data (fuso da empresa) em que a troca passa a valer.</summary>
    [JsonPropertyName("effectiveAt")]
    public DateOnly EffectiveAt { get; set; }
}
