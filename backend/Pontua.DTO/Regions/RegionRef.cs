using System.Text.Json.Serialization;

namespace Pontua.DTO.Regions;

/// <summary>Referência curta à região da equipe (<c>TeamInfo.region</c>/<c>TeamDetail.region</c>).</summary>
public class RegionRef
{
    [JsonPropertyName("regionId")]
    public long RegionId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
}
