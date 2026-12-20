using System.Text.Json.Serialization;

namespace Pontua.DTO.Teams;

/// <summary>Detalhe da equipe (<c>GET .../teams/{teamId}</c>): gerentes e colaboradores, por nome.</summary>
public class TeamDetail
{
    [JsonPropertyName("teamId")]
    public long TeamId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Região da equipe (014) ou <c>null</c>.</summary>
    [JsonPropertyName("region")]
    public Pontua.DTO.Regions.RegionRef? Region { get; set; }

    [JsonPropertyName("managers")]
    public List<TeamManagerInfo> Managers { get; set; } = new();

    [JsonPropertyName("collaborators")]
    public List<TeamCollaboratorInfo> Collaborators { get; set; } = new();
}
