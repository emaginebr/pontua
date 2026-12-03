using System.Text.Json.Serialization;

namespace Pontua.DTO.Plans;

/// <summary><c>GET /api/companies/{companyId}/plan</c>: catálogo, assinatura e uso.</summary>
public class PlanOverview
{
    /// <summary><c>simulated</c> enquanto o pagamento real não existe (FR-023).</summary>
    [JsonPropertyName("paymentMode")]
    public string PaymentMode { get; set; } = PlanCodes.PAYMENT_MODE_SIMULATED;

    [JsonPropertyName("plans")]
    public List<PlanCatalogItem> Plans { get; set; } = new();

    [JsonPropertyName("subscription")]
    public SubscriptionInfo Subscription { get; set; } = new();

    [JsonPropertyName("usage")]
    public PlanUsageInfo Usage { get; set; } = new();

    /// <summary>Limites efetivos (mínimo com o agendado); nulo = ilimitado.</summary>
    [JsonPropertyName("limits")]
    public PlanLimitsInfo Limits { get; set; } = new();

    /// <summary>Uso acima dos limites do plano atual (FR-013).</summary>
    [JsonPropertyName("overLimit")]
    public bool OverLimit { get; set; }

    /// <summary>Só o responsável pode trocar o plano (FR-014).</summary>
    [JsonPropertyName("canManage")]
    public bool CanManage { get; set; }
}
