using System.Text.Json.Serialization;

namespace Pontua.DTO.Teams;

/// <summary>Designação de gerente (<c>POST .../teams/{teamId}/managers</c>, só o responsável).</summary>
public class TeamManagerAddInfo
{
    [JsonPropertyName("memberId")]
    public long? MemberId { get; set; }
}
