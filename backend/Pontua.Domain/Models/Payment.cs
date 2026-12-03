using Pontua.Domain.Enums;

namespace Pontua.Domain.Models;

/// <summary>
/// Cobrança da empresa (005, FR-017): tentativa de troca de plano (<see cref="PaymentKind.Contract"/>/
/// <see cref="PaymentKind.Change"/>) ou renovação. No máximo uma tentativa de troca pendente por empresa (FR-007).
/// Instruções de PIX/boleto não são gravadas.
/// </summary>
public class Payment
{
    public long PaymentId { get; set; }
    public long CompanyId { get; set; }
    public PaymentKind Kind { get; set; }
    public PlanCode Plan { get; set; }
    public BillingPeriod BillingPeriod { get; set; }
    public int AmountCents { get; set; }
    public PaymentMethod Method { get; set; }
    public PaymentStatus Status { get; set; }

    /// <summary>Vencimento informado pelo provedor.</summary>
    public DateOnly DueDate { get; set; }

    /// <summary><c>pay_…</c> (simulado: <c>sim-…</c>).</summary>
    public string? ProviderPaymentId { get; set; }

    /// <summary><c>sub_…</c> a que a cobrança pertence.</summary>
    public string? ProviderSubscriptionId { get; set; }

    public string? InvoiceUrl { get; set; }
    public string? BankSlipUrl { get; set; }

    /// <summary>Vigência paga por esta cobrança (troca: preenchida na confirmação).</summary>
    public DateTime? PeriodStart { get; set; }

    public DateTime? PeriodEnd { get; set; }

    /// <summary>Motivo legível da recusa ou do cancelamento.</summary>
    public string? FailureReason { get; set; }

    /// <summary>Última consulta ao provedor (reconciliação a cada ≥ 30 s, R-05).</summary>
    public DateTime? LastSyncedAt { get; set; }

    /// <summary>Nulo nas renovações geradas pelo provedor.</summary>
    public long? CreatedByUserId { get; set; }

    public DateTime? ConfirmedAt { get; set; }
    public DateTime? CanceledAt { get; set; }
    public DateTime? RefundedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>Tentativa de troca de plano (contratação ou upgrade/periodicidade).</summary>
    public bool IsChangeAttempt => Kind is PaymentKind.Contract or PaymentKind.Change;

    /// <summary>Aguardando pagamento: pendente ou vencida.</summary>
    public bool IsOpen => Status is PaymentStatus.Pending or PaymentStatus.Overdue;

    /// <summary>Precisa consultar o provedor de novo (aberta e sem consulta há pelo menos <paramref name="interval"/>).</summary>
    public bool NeedsSync(DateTime utcNow, TimeSpan interval) =>
        IsOpen && !string.IsNullOrEmpty(ProviderPaymentId) && (LastSyncedAt == null || utcNow - LastSyncedAt.Value >= interval);
}
