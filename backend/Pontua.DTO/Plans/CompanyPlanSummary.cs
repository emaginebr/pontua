using System.Text.Json.Serialization;

namespace Pontua.DTO.Plans;

/// <summary>Resumo do plano em <c>CompanyInfo.plan</c>, para todos os membros (R-10).</summary>
public class CompanyPlanSummary
{
    [JsonPropertyName("code")]
    public string Code { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Periodicidade vigente: <c>monthly</c>, <c>yearly</c> ou nulo (Grátis). Sempre serializado.</summary>
    [JsonPropertyName("billingPeriod")]
    public string? BillingPeriod { get; set; }

    /// <summary>Limites efetivos (mínimo com o agendado); nulo = ilimitado.</summary>
    [JsonPropertyName("limits")]
    public PlanLimitsInfo Limits { get; set; } = new();

    [JsonPropertyName("usage")]
    public PlanUsageInfo Usage { get; set; } = new();

    /// <summary>Uso acima dos limites do plano atual.</summary>
    [JsonPropertyName("overLimit")]
    public bool OverLimit { get; set; }

    /// <summary>Empresa bloqueada por falta de pagamento (005, R-06), para todos os membros.</summary>
    [JsonPropertyName("blocked")]
    public bool Blocked { get; set; }

    [JsonPropertyName("scheduledChange")]
    public ScheduledChangeInfo? ScheduledChange { get; set; }
}
