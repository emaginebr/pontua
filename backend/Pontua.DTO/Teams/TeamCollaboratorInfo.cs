using System.Text.Json.Serialization;
using Pontua.DTO.Positions;

namespace Pontua.DTO.Teams;

/// <summary>Colaborador no detalhe da equipe, com a trilha da inclusão (FR-017).</summary>
public class TeamCollaboratorInfo
{
    [JsonPropertyName("memberId")]
    public long MemberId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Cargo vigente hoje (nulo se não houver).</summary>
    [JsonPropertyName("position")]
    public PositionRef? Position { get; set; }

    /// <summary>Também é gerente ativo desta equipe.</summary>
    [JsonPropertyName("isManager")]
    public bool IsManager { get; set; }

    /// <summary>Nomes das outras equipes ativas de que é colaborador, por nome.</summary>
    [JsonPropertyName("otherTeams")]
    public List<string> OtherTeams { get; set; } = new();

    [JsonPropertyName("addedAt")]
    public DateTime AddedAt { get; set; }

    /// <summary>Nome de quem incluiu (ou de quem aceitou o convite da equipe).</summary>
    [JsonPropertyName("addedBy")]
    public string AddedBy { get; set; } = string.Empty;
}
