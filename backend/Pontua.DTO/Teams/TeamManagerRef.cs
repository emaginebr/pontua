using System.Text.Json.Serialization;

namespace Pontua.DTO.Teams;

/// <summary>Gerente da equipe em listagens (<c>{ memberId, name }</c>).</summary>
public class TeamManagerRef
{
    [JsonPropertyName("memberId")]
    public long MemberId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
}
