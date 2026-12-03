using System.Text.Json.Serialization;

namespace Pontua.DTO.Plans;

/// <summary>Resultado da troca: <c>applied</c> (vale já) ou <c>scheduled</c> (vale no fim do período).</summary>
public class PlanChangeResult
{
    [JsonPropertyName("result")]
    public string Result { get; set; } = string.Empty;

    [JsonPropertyName("overview")]
    public PlanOverview Overview { get; set; } = new();
}
