using System.Text.Json.Serialization;

namespace Pontua.DTO.Teams;

/// <summary>Gerente no detalhe da equipe, com a trilha da designação (FR-017).</summary>
public class TeamManagerInfo
{
    [JsonPropertyName("memberId")]
    public long MemberId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("assignedAt")]
    public DateTime AssignedAt { get; set; }

    /// <summary>Nome de quem designou.</summary>
    [JsonPropertyName("assignedBy")]
    public string AssignedBy { get; set; } = string.Empty;
}
