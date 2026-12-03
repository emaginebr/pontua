namespace Pontua.Domain.Models;

/// <summary>
/// Aviso recebido do provedor (005, FR-014/FR-015): o id do evento é único (idempotência). O corpo não é gravado
/// (contém dados do pagador).
/// </summary>
public class PaymentWebhookEvent
{
    public long PaymentWebhookEventId { get; set; }

    /// <summary><c>evt_…</c> do Asaas.</summary>
    public string ProviderEventId { get; set; } = string.Empty;

    /// <summary>Ex.: <c>PAYMENT_CONFIRMED</c>.</summary>
    public string Event { get; set; } = string.Empty;

    public string? ProviderPaymentId { get; set; }
    public DateTime ReceivedAt { get; set; }
    public DateTime? ProcessedAt { get; set; }

    /// <summary>Falha de negócio registrada (o webhook responde 200 mesmo assim).</summary>
    public string? Error { get; set; }
}
