namespace Pontua.Domain.Enums;

/// <summary>Resultado do processamento de um aviso de pagamento (008, <c>payment_webhook_events.outcome</c>).</summary>
public enum PaymentWebhookOutcome : short
{
    Received = 1,
    Applied = 2,
    Ignored = 3,
    Duplicate = 4,
    UnknownPayment = 5,
    AmountMismatch = 6,
    Error = 7
}
