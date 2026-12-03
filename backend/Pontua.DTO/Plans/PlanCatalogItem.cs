using System.Text.Json.Serialization;

namespace Pontua.DTO.Plans;

/// <summary>Plano do catálogo (limites nulos = ilimitado; valores em centavos).</summary>
public class PlanCatalogItem
{
    /// <summary><c>free</c>, <c>team</c>, <c>business</c> ou <c>unlimited</c>.</summary>
    [JsonPropertyName("code")]
    public string Code { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("order")]
    public int Order { get; set; }

    [JsonPropertyName("maxTeams")]
    public int? MaxTeams { get; set; }

    [JsonPropertyName("maxMembers")]
    public int? MaxMembers { get; set; }

    [JsonPropertyName("maxPositions")]
    public int? MaxPositions { get; set; }

    [JsonPropertyName("monthlyCents")]
    public int MonthlyCents { get; set; }

    [JsonPropertyName("yearlyCents")]
    public int YearlyCents { get; set; }

    /// <summary>Desconto do anual sobre 12 mensalidades, em % com uma casa (16.7, 20, 25).</summary>
    [JsonPropertyName("yearlyDiscountPercent")]
    public double YearlyDiscountPercent { get; set; }
}
