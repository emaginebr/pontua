using System.Text.Json.Serialization;

namespace Pontua.DTO.Teams;

/// <summary>Inclusão de colaboradores (<c>POST .../teams/{teamId}/members</c>): 1 a 50 membros.</summary>
public class TeamMembersAddInfo
{
    public const int MAX_MEMBERS = 50;

    [JsonPropertyName("memberIds")]
    public List<long>? MemberIds { get; set; }
}
