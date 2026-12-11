using System.Text.Json.Serialization;

namespace Pontua.DTO.Plans;

/// <summary>Assinatura vigente da empresa. Datas em <c>YYYY-MM-DD</c> no fuso da empresa.</summary>
public class SubscriptionInfo
{
    [JsonPropertyName("plan")]
    public string Plan { get; set; } = string.Empty;

    /// <summary><c>monthly</c>, <c>yearly</c> ou nulo (Grátis).</summary>
    [JsonPropertyName("billingPeriod")]
    public string? BillingPeriod { get; set; }

    [JsonPropertyName("currentPeriodStart")]
    public DateOnly CurrentPeriodStart { get; set; }

    /// <summary>Nulo no Grátis.</summary>
    [JsonPropertyName("currentPeriodEnd")]
    public DateOnly? CurrentPeriodEnd { get; set; }

    /// <summary>Meio das renovações (005): <c>pix</c>, <c>boleto</c>, <c>creditCard</c> ou nulo (Grátis / sem assinatura no provedor).</summary>
    [JsonPropertyName("paymentMethod")]
    public string? PaymentMethod { get; set; }

    /// <summary>
    /// Plano pago sem assinatura no provedor de pagamento (herdado do simulado da 004, R-10) a menos de 7 dias do fim (ou vencido): o
    /// responsável precisa pagar a renovação com <c>POST plan/change</c> no plano e periodicidade atuais.
    /// </summary>
    [JsonPropertyName("renewalPaymentRequired")]
    public bool RenewalPaymentRequired { get; set; }

    /// <summary>Bloqueio por falta de pagamento (005, R-06); nulo quando não bloqueada.</summary>
    [JsonPropertyName("blocked")]
    public BlockedInfo? Blocked { get; set; }

    /// <summary>Cartão das renovações (008): bandeira e final; nulo fora do cartão.</summary>
    [JsonPropertyName("card")]
    public Pontua.DTO.Billing.CardInfo? Card { get; set; }

    [JsonPropertyName("scheduledChange")]
    public ScheduledChangeInfo? ScheduledChange { get; set; }
}
