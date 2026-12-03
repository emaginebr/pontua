using System.Text.Json.Serialization;

namespace Pontua.DTO.Plans;

/// <summary>Limites efetivos (mínimo entre o plano atual e o agendado); nulo = ilimitado.</summary>
public class PlanLimitsInfo
{
    [JsonPropertyName("maxTeams")]
    public int? MaxTeams { get; set; }

    [JsonPropertyName("maxMembers")]
    public int? MaxMembers { get; set; }

    [JsonPropertyName("maxPositions")]
    public int? MaxPositions { get; set; }
}
