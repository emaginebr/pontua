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

    [JsonPropertyName("scheduledChange")]
    public ScheduledChangeInfo? ScheduledChange { get; set; }
}
