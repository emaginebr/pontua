using Pontua.Domain.Enums;

namespace Pontua.Domain.Models;

/// <summary>
/// Cobrança da empresa (005, FR-017): tentativa de troca de plano (<see cref="PaymentKind.Contract"/>/
/// <see cref="PaymentKind.Change"/>) ou renovação. No máximo uma tentativa de troca pendente por empresa (FR-007).
/// Instruções de PIX/boleto e URLs do provedor não são gravadas (008: o PDF do boleto é relido a cada download).
/// </summary>
public class Payment
{
    public long PaymentId { get; set; }
    public long CompanyId { get; set; }
    public PaymentKind Kind { get; set; }
    public PlanCode Plan { get; set; }
    public BillingPeriod BillingPeriod { get; set; }

    /// <summary>Preço cheio do catálogo no momento da cobrança (008, R-03).</summary>
    public int ListAmountCents { get; set; }

    /// <summary>Crédito proporcional aplicado (008, R-03); 0 sem crédito.</summary>
    public int ProrationCreditCents { get; set; }

    /// <summary>Valor cobrado = <c>max(list − credit, mínimo)</c>; gravado e nunca recalculado.</summary>
    public int AmountCents { get; set; }
    public PaymentMethod Method { get; set; }
    public PaymentStatus Status { get; set; }

    /// <summary>Vencimento informado pelo provedor.</summary>
    public DateOnly DueDate { get; set; }

    /// <summary><c>pay_…</c> (simulado: <c>sim-…</c>).</summary>
    public string? ProviderPaymentId { get; set; }

    /// <summary><c>sub_…</c> a que a cobrança pertence.</summary>
    public string? ProviderSubscriptionId { get; set; }

    /// <summary>Bandeira (maiúsculas) do cartão desta cobrança (008).</summary>
    public string? CardBrand { get; set; }

    /// <summary>Últimos 4 dígitos do cartão desta cobrança (008).</summary>
    public string? CardLast4 { get; set; }

    /// <summary>Paga com o cartão salvo da empresa (008, R-10).</summary>
    public bool PaidWithSavedCard { get; set; }

    /// <summary>Esta cobrança salvou o cartão (apagado se ela terminar sem pagamento, R-10).</summary>
    public bool SavedCardOnPayment { get; set; }

    /// <summary>
    /// Quando o plano foi aplicado por esta cobrança (008, R-04): <c>UPDATE … WHERE applied_at IS NULL</c> garante
    /// aplicação única.
    /// </summary>
    public DateTime? AppliedAt { get; set; }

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
