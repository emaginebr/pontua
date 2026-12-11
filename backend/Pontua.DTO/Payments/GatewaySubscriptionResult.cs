namespace Pontua.DTO.Payments;

/// <summary>Assinatura criada no provedor e a 1ª cobrança dela (a cobrança da contratação, R-03).</summary>
public class GatewaySubscriptionResult
{
    public string ProviderSubscriptionId { get; set; } = string.Empty;
    public GatewayPaymentInfo FirstPayment { get; set; } = new();

    /// <summary>
    /// Resultado da 1ª cobrança (008): <c>Approved</c>/<c>Pending</c>; no cartão também <c>Refused</c>/<c>Invalid</c>
    /// (nesses casos a assinatura não foi criada e <see cref="ProviderSubscriptionId"/> fica vazio).
    /// </summary>
    public GatewayCardOutcome Outcome { get; set; } = GatewayCardOutcome.Pending;
}
