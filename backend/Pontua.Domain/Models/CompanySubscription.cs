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
