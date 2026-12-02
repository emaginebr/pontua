using System.Text.Json.Serialization;

namespace Pontua.DTO.Teams;

/// <summary>
/// Resumo de hoje de uma equipe (<c>GET .../teams/overview</c>). <see cref="TeamId"/> nulo = grupo "Sem equipe"
/// (só para o responsável e só se houver alguém).
/// </summary>
public class TeamOverview
{
    public const string UNASSIGNED_NAME = "Sem equipe";

    [JsonPropertyName("teamId")]
    public long? TeamId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Colaboradores ativos.</summary>
    [JsonPropertyName("collaborators")]
    public int Collaborators { get; set; }

    /// <summary>Colaboradores em dia útil sem marcação efetiva hoje (quem não registra ponto nunca conta).</summary>
    [JsonPropertyName("missingToday")]
    public int MissingToday { get; set; }

    /// <summary>Marcações pendentes (de qualquer data) dos colaboradores.</summary>
    [JsonPropertyName("pendingPunches")]
    public int PendingPunches { get; set; }

    /// <summary>Gerentes ativos, por nome (vazio no grupo "Sem equipe").</summary>
    [JsonPropertyName("managers")]
    public List<TeamManagerRef> Managers { get; set; } = new();
}
