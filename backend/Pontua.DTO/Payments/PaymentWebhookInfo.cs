namespace Pontua.DTO.Payments;

/// <summary>
/// Aviso do provedor já sem dados pessoais (R-05): id do evento (idempotência), tipo, cobrança e a situação que o
/// evento indica. O corpo original não é gravado.
/// </summary>
public class PaymentWebhookInfo
{
    public string ProviderEventId { get; set; } = string.Empty;
    public string Event { get; set; } = string.Empty;
    public string? ProviderPaymentId { get; set; }
    public string? ProviderSubscriptionId { get; set; }

    /// <summary>Situação indicada pelo evento (códigos da porta); nulo para eventos sem efeito.</summary>
    public string? Status { get; set; }

    /// <summary>O evento libera algo (pagamento confirmado): o status é conferido no provedor antes de aplicar.</summary>
    public bool ReleasesAccess { get; set; }

    /// <summary>Dados da cobrança no corpo (sem dados pessoais): usados se o provedor não puder ser consultado.</summary>
    public string? Method { get; set; }

    public int AmountCents { get; set; }
    public DateOnly? DueDate { get; set; }
    public string? InvoiceUrl { get; set; }
    public string? BankSlipUrl { get; set; }
}
