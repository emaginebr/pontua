using System.Text.Json.Serialization;

namespace Pontua.DTO.Regions;

/// <summary>Região na listagem (<c>GET .../regions</c>), com o uso por equipes e feriados.</summary>
public class RegionInfo
{
    [JsonPropertyName("regionId")]
    public long RegionId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Equipes (não excluídas) com esta região.</summary>
    [JsonPropertyName("teamCount")]
    public int TeamCount { get; set; }

    /// <summary>Feriados regionais desta região.</summary>
    [JsonPropertyName("holidayCount")]
    public int HolidayCount { get; set; }
}
