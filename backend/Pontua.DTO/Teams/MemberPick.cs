using System.Text.Json.Serialization;

namespace Pontua.DTO.Teams;

/// <summary>Candidato a colaborador (<c>GET .../teams/{teamId}/candidates</c>).</summary>
public class MemberPick
{
    [JsonPropertyName("memberId")]
    public long MemberId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Nome do cargo vigente hoje (nulo se não houver).</summary>
    [JsonPropertyName("position")]
    public string? Position { get; set; }

    /// <summary>Nomes das equipes ativas de que já é colaborador, por nome.</summary>
    [JsonPropertyName("teams")]
    public List<string> Teams { get; set; } = new();
}
