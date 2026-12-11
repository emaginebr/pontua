using System.Text.Json.Serialization;

namespace Pontua.DTO.Billing;

/// <summary>
/// Cobrança da empresa (FR-017; 008 contracts/api.md › Cobranças). Datas em <c>YYYY-MM-DD</c> no fuso da empresa. Neutra:
/// sem ids, URLs ou nome do provedor de pagamento.
/// </summary>
public class PaymentInfo
{
    [JsonPropertyName("paymentId")]
    public long PaymentId { get; set; }

    /// <summary><c>contract</c>, <c>change</c> ou <c>renewal</c>.</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; set; } = string.Empty;

    [JsonPropertyName("plan")]
    public string Plan { get; set; } = string.Empty;

    [JsonPropertyName("billingPeriod")]
    public string BillingPeriod { get; set; } = string.Empty;

    /// <summary>Preço cheio do catálogo no momento da cobrança.</summary>
    [JsonPropertyName("listAmountCents")]
    public int ListAmountCents { get; set; }

    /// <summary>Crédito proporcional aplicado (0 sem crédito).</summary>
    [JsonPropertyName("prorationCreditCents")]
    public int ProrationCreditCents { get; set; }

    /// <summary>Valor cobrado.</summary>
    [JsonPropertyName("amountCents")]
    public int AmountCents { get; set; }

    /// <summary><c>pix</c>, <c>boleto</c> ou <c>creditCard</c>.</summary>
    [JsonPropertyName("method")]
    public string Method { get; set; } = string.Empty;

    /// <summary>Bandeira e final do cartão usado; nulo fora do cartão.</summary>
    [JsonPropertyName("card")]
    public CardInfo? Card { get; set; }

    [JsonPropertyName("paidWithSavedCard")]
    public bool PaidWithSavedCard { get; set; }

    /// <summary>
    /// <c>pending</c>, <c>confirmed</c>, <c>overdue</c>, <c>canceled</c>, <c>refunded</c>, <c>declined</c> ou <c>review</c>.
    /// </summary>
    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("dueDate")]
    public DateOnly DueDate { get; set; }

    /// <summary>Instante (UTC) da confirmação; nulo enquanto não confirmada.</summary>
    [JsonPropertyName("confirmedAt")]
    public DateTime? ConfirmedAt { get; set; }

    /// <summary>Vigência paga por esta cobrança; nula enquanto a troca não é confirmada.</summary>
    [JsonPropertyName("periodStart")]
    public DateOnly? PeriodStart { get; set; }

    [JsonPropertyName("periodEnd")]
    public DateOnly? PeriodEnd { get; set; }

    /// <summary>Texto fixo do Pontua (nunca a mensagem do provedor).</summary>
    [JsonPropertyName("failureReason")]
    public string? FailureReason { get; set; }

    /// <summary>Renovação pendente ou vencida: pode ser paga (<c>POST payments/{id}/pay</c>).</summary>
    [JsonPropertyName("canPay")]
    public bool CanPay { get; set; }

    /// <summary>Tentativa de troca pendente ou vencida: pode ser cancelada.</summary>
    [JsonPropertyName("canCancel")]
    public bool CanCancel { get; set; }
}
