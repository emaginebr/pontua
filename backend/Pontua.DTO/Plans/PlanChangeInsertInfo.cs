using System.Text.Json.Serialization;

namespace Pontua.DTO.Plans;

/// <summary><c>POST /api/companies/{companyId}/plan/change</c>.</summary>
public class PlanChangeInsertInfo
{
    /// <summary><c>free</c>, <c>team</c>, <c>business</c> ou <c>unlimited</c>.</summary>
    [JsonPropertyName("plan")]
    public string? Plan { get; set; }

    /// <summary><c>monthly</c> ou <c>yearly</c>; obrigatório salvo para <c>free</c> (ignorado nele).</summary>
    [JsonPropertyName("billingPeriod")]
    public string? BillingPeriod { get; set; }
}
