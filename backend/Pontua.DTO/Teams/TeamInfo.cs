using System.Text.Json.Serialization;

namespace Pontua.DTO.Teams;

/// <summary>Equipe na listagem (<c>GET .../teams</c>).</summary>
public class TeamInfo
{
    [JsonPropertyName("teamId")]
    public long TeamId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Quantidade de colaboradores ativos.</summary>
    [JsonPropertyName("collaborators")]
    public int Collaborators { get; set; }

    /// <summary>Gerentes ativos, por nome.</summary>
    [JsonPropertyName("managers")]
    public List<TeamManagerRef> Managers { get; set; } = new();

    /// <summary>Região da equipe (014) ou <c>null</c>.</summary>
    [JsonPropertyName("region")]
    public Pontua.DTO.Regions.RegionRef? Region { get; set; }

    [JsonPropertyName("createdAt")]
    public DateTime CreatedAt { get; set; }
}
