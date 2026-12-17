using System.Text.Json.Serialization;

namespace Pontua.DTO.Teams;

/// <summary>Situação de hoje de um colaborador (<c>GET .../teams/{teamId}/collaborators</c>).</summary>
public class CollaboratorStatus
{
    [JsonPropertyName("memberId")]
    public long MemberId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Nome do cargo vigente hoje (nulo se não houver).</summary>
    [JsonPropertyName("position")]
    public string? Position { get; set; }

    /// <summary>O cargo vigente hoje registra ponto.</summary>
    [JsonPropertyName("recordsPunches")]
    public bool RecordsPunches { get; set; } = true;

    /// <summary><c>working</c>, <c>missing</c>, <c>complete</c>, <c>dayOff</c> ou <c>noPunch</c> (ver <see cref="DaySituations"/>).</summary>
    [JsonPropertyName("daySituation")]
    public string DaySituation { get; set; } = DaySituations.DAY_OFF;

    /// <summary>Marcações pendentes de qualquer data.</summary>
    [JsonPropertyName("pendingPunches")]
    public int PendingPunches { get; set; }

    /// <summary>
    /// Dias com pendência (motivo <c>pending</c>, <c>incomplete</c> ou <c>missing</c>, ver
    /// <see cref="Pontua.DTO.Punches.DayIssues"/>) na janela <c>[hoje − 30, hoje − 1]</c> no fuso da empresa — o mesmo
    /// número que <c>GET members/{memberId}/punches?filter=issues</c> devolve nessa janela. Hoje não entra.
    /// </summary>
    [JsonPropertyName("pendingDays")]
    public int PendingDays { get; set; }

    /// <summary>Gerente ativo da equipe consultada (sempre <c>false</c> no grupo "Sem equipe").</summary>
    [JsonPropertyName("isManager")]
    public bool IsManager { get; set; }

    /// <summary>Marcações efetivas de hoje (válidas, aprovadas ou pendentes).</summary>
    [JsonPropertyName("punchesToday")]
    public int PunchesToday { get; set; }
}
