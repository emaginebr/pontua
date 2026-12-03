using System.Text.Json.Serialization;

namespace Pontua.DTO.Billing;

/// <summary>Cobrança da empresa (FR-017). Datas em <c>YYYY-MM-DD</c> no fuso da empresa.</summary>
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

    [JsonPropertyName("amountCents")]
    public int AmountCents { get; set; }

    /// <summary><c>pix</c>, <c>boleto</c> ou <c>creditCard</c>.</summary>
    [JsonPropertyName("method")]
    public string Method { get; set; } = string.Empty;

    /// <summary><c>pending</c>, <c>confirmed</c>, <c>overdue</c>, <c>canceled</c>, <c>refunded</c> ou <c>declined</c>.</summary>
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

    /// <summary>Fatura do Asaas (PIX, boleto e cartão).</summary>
    [JsonPropertyName("invoiceUrl")]
    public string? InvoiceUrl { get; set; }

    [JsonPropertyName("failureReason")]
    public string? FailureReason { get; set; }
}
