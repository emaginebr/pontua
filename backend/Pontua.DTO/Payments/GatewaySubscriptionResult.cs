namespace Pontua.DTO.Payments;

/// <summary>Assinatura criada no provedor e a 1ª cobrança dela (a cobrança da contratação, R-03).</summary>
public class GatewaySubscriptionResult
{
    public string ProviderSubscriptionId { get; set; } = string.Empty;
    public GatewayPaymentInfo FirstPayment { get; set; } = new();
}
