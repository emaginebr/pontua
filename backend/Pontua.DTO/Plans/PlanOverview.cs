using System.Text.Json.Serialization;
using Pontua.DTO.Billing;

namespace Pontua.DTO.Plans;

/// <summary><c>GET /api/companies/{companyId}/plan</c>: catálogo, assinatura e uso.</summary>
public class PlanOverview
{
    /// <summary>
    /// <c>simulated</c>, <c>sandbox</c>, <c>production</c> ou <c>disabled</c> (008, pagamento desligado): decide o aviso de
    /// ambiente no app (FR-021).
    /// </summary>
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

    /// <summary>
    /// Tentativa de troca ou renovação pendente/vencida (005); só para o responsável (nulo para os demais). A leitura
    /// reconcilia com o provedor (R-05).
    /// </summary>
    [JsonPropertyName("pendingPayment")]
    public PaymentInfo? PendingPayment { get; set; }

    /// <summary>A empresa já tem dados de cobrança (005); só para o responsável (falso para os demais).</summary>
    [JsonPropertyName("billingProfileComplete")]
    public bool BillingProfileComplete { get; set; }

    /// <summary>Formas disponíveis, cartão salvo e valor mínimo (008).</summary>
    [JsonPropertyName("payments")]
    public PaymentsAvailabilityInfo Payments { get; set; } = new();

    /// <summary>Cartão salvo da empresa (008, R-10); só para o responsável (nulo para os demais ou sem cartão).</summary>
    [JsonPropertyName("savedCard")]
    public SavedCardInfo? SavedCard { get; set; }
}
