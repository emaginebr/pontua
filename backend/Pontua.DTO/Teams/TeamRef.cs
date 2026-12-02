using System.Text.Json.Serialization;

namespace Pontua.DTO.Teams;

/// <summary>Referência curta a uma equipe (<c>{ teamId, name }</c>) usada em <c>myAccess</c> e em membros.</summary>
public class TeamRef
{
    [JsonPropertyName("teamId")]
    public long TeamId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
}
