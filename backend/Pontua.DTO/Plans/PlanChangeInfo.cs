using System.Text.Json.Serialization;

namespace Pontua.DTO.Plans;

/// <summary>Registro do histórico de trocas de plano (FR-004).</summary>
public class PlanChangeInfo
{
    /// <summary>
    /// <c>initial</c>, <c>upgrade</c>, <c>periodChange</c>, <c>downgradeScheduled</c>, <c>downgradeCanceled</c>,
    /// <c>downgradeApplied</c> ou <c>renewal</c>.
    /// </summary>
    [JsonPropertyName("kind")]
    public string Kind { get; set; } = string.Empty;

    [JsonPropertyName("fromPlan")]
    public string? FromPlan { get; set; }

    [JsonPropertyName("fromBillingPeriod")]
    public string? FromBillingPeriod { get; set; }

    [JsonPropertyName("toPlan")]
    public string ToPlan { get; set; } = string.Empty;

    [JsonPropertyName("toBillingPeriod")]
    public string? ToBillingPeriod { get; set; }

    [JsonPropertyName("amountCents")]
    public int AmountCents { get; set; }

    /// <summary><c>approved</c>, <c>declined</c> ou <c>notApplicable</c>.</summary>
    [JsonPropertyName("paymentResult")]
    public string PaymentResult { get; set; } = string.Empty;

    /// <summary>Nome de quem fez a troca; nulo em mudanças automáticas.</summary>
    [JsonPropertyName("changedBy")]
    public string? ChangedBy { get; set; }

    [JsonPropertyName("createdAt")]
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// Data (<c>YYYY-MM-DD</c>, fuso da empresa) em que a troca agendada passa a valer; só em <c>downgradeScheduled</c>,
    /// nulo nos demais. Sempre serializado.
    /// </summary>
    [JsonPropertyName("effectiveAt")]
    public DateOnly? EffectiveAt { get; set; }
}
