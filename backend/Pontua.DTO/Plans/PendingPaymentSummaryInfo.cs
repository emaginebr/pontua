using System.Text.Json.Serialization;

namespace Pontua.DTO.Plans;

/// <summary>
/// Tentativa de contratação ou troca de plano aguardando pagamento (006), em <c>CompanyPlanSummary.pendingPayment</c>.
/// Só para o responsável; renovações não aparecem aqui.
/// </summary>
public class PendingPaymentSummaryInfo
{
    /// <summary>Plano cobrado: <c>team</c>, <c>business</c> ou <c>unlimited</c>.</summary>
    [JsonPropertyName("plan")]
    public string Plan { get; set; } = string.Empty;

    /// <summary><c>monthly</c> ou <c>yearly</c>.</summary>
    [JsonPropertyName("billingPeriod")]
    public string BillingPeriod { get; set; } = string.Empty;

    /// <summary><c>pending</c> ou <c>overdue</c>.</summary>
    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;
}
