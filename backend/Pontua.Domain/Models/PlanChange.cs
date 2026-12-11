using Pontua.Domain.Enums;

namespace Pontua.Domain.Models;

/// <summary>Histórico de trocas de plano (FR-004). Tentativas recusadas também são gravadas.</summary>
public class PlanChange
{
    public long PlanChangeId { get; set; }
    public long CompanyId { get; set; }
    public PlanChangeKind Kind { get; set; }
    public PlanCode? FromPlan { get; set; }
    public BillingPeriod? FromBillingPeriod { get; set; }
    public PlanCode ToPlan { get; set; }
    public BillingPeriod? ToBillingPeriod { get; set; }

    /// <summary>Valor cobrado em centavos (0 quando não há cobrança).</summary>
    public int AmountCents { get; set; }

    public PaymentResult PaymentResult { get; set; }

    /// <summary>Referência devolvida pelo gateway (id da cobrança no provedor; simulado: <c>sim-{guid}</c>).</summary>
    public string? PaymentReference { get; set; }

    /// <summary>Cobrança que efetivou a mudança (005); nula nas mudanças sem cobrança e nas da 004.</summary>
    public long? PaymentId { get; set; }

    /// <summary>Nulo em mudanças automáticas (renovação, aplicação do agendamento, carga inicial).</summary>
    public long? ChangedByUserId { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>Em <see cref="PlanChangeKind.DowngradeScheduled"/>: fim do período em que a troca passa a valer (UTC). Nulo nos demais.</summary>
    public DateTime? EffectiveAt { get; set; }
}
