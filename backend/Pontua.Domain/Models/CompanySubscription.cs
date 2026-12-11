using Pontua.Domain.Enums;

namespace Pontua.Domain.Models;

/// <summary>
/// Assinatura da empresa (1:1, R-02). É também a linha travada (<c>FOR UPDATE</c>) nas checagens de limite (R-04).
/// Invariantes: Grátis ⇔ sem periodicidade ⇔ sem fim de período; troca agendada só para baixo (FR-017).
/// </summary>
public class CompanySubscription
{
    public long CompanySubscriptionId { get; set; }
    public long CompanyId { get; set; }
    public PlanCode Plan { get; set; }

    /// <summary>Nulo só no Grátis.</summary>
    public BillingPeriod? BillingPeriod { get; set; }

    public DateTime CurrentPeriodStart { get; set; }

    /// <summary>Nulo no Grátis; senão início + 1 ou 12 meses (R-09).</summary>
    public DateTime? CurrentPeriodEnd { get; set; }

    public PlanCode? ScheduledPlan { get; set; }

    /// <summary>Nulo quando o destino agendado é o Grátis.</summary>
    public BillingPeriod? ScheduledBillingPeriod { get; set; }

    public long? ScheduledByUserId { get; set; }
    public DateTime? ScheduledAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>Meio das renovações (005); nulo no Grátis.</summary>
    public PaymentMethod? PaymentMethod { get; set; }

    /// <summary>
    /// Assinatura vigente no provedor (005, <c>sub_…</c>); nula no Grátis e nas pagas herdadas do simulado da 004 (R-10).
    /// </summary>
    public string? ProviderSubscriptionId { get; set; }

    /// <summary>Início do bloqueio por falta de pagamento (005, R-06); nulo = não bloqueada. Nunca no Grátis.</summary>
    public DateTime? BlockedAt { get; set; }

    /// <summary>Cobrança que causou o bloqueio.</summary>
    public long? BlockedPaymentId { get; set; }

    /// <summary>
    /// Preço cheio das renovações quando a 1ª cobrança teve crédito proporcional (008, FR-027); nulo no Grátis. A rotina
    /// diária garante que a assinatura no provedor cobre este valor.
    /// </summary>
    public int? FullAmountCents { get; set; }

    /// <summary>Bandeira do cartão da assinatura (008); nula fora do cartão.</summary>
    public string? CardBrand { get; set; }

    /// <summary>Últimos 4 dígitos do cartão da assinatura (008).</summary>
    public string? CardLast4 { get; set; }

    /// <summary>Cancelamento no provedor pendente porque o pagamento estava desligado (008, R-07).</summary>
    public DateTime? ProviderCancelPendingAt { get; set; }

    public bool IsBlocked => BlockedAt != null;

    public bool HasScheduledChange => ScheduledPlan != null;

    /// <summary>O período pago terminou (<c>current_period_end ≤ agora</c>) e precisa ser renovado ou trocado (R-03).</summary>
    public bool IsDue(DateTime utcNow) => CurrentPeriodEnd != null && CurrentPeriodEnd.Value <= utcNow;

    public void ClearScheduledChange()
    {
        ScheduledPlan = null;
        ScheduledBillingPeriod = null;
        ScheduledByUserId = null;
        ScheduledAt = null;
    }

    /// <summary>Passa a valer o plano a partir de <paramref name="start"/> (vigência de 1 ou 12 meses; Grátis sem fim).</summary>
    public void StartPeriod(PlanCode plan, BillingPeriod? period, DateTime start)
    {
        Plan = plan;
        BillingPeriod = plan == PlanCode.Free ? null : period;
        CurrentPeriodStart = start;
        CurrentPeriodEnd = BillingPeriod == null ? null : start.AddMonths((int)BillingPeriod.Value);
    }
}
