using System.Text.Json.Serialization;
using Pontua.DTO.Punches;
using Pontua.DTO.Teams;

namespace Pontua.DTO.Approvals;

/// <summary>Membro num dia do painel, com todas as marcações do dia (todos os status).</summary>
public class PendingPanelMember
{
    public const string SITUATION_MISSING = "missing";
    public const string SITUATION_PENDING = "pending";
    public const string SITUATION_INCOMPLETE = "incomplete";

    [JsonPropertyName("memberId")]
    public long MemberId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Nome do cargo vigente do membro no dia.</summary>
    [JsonPropertyName("position")]
    public string? Position { get; set; }

    /// <summary>
    /// Equipes atuais de que o membro é colaborador (vínculo ativo, equipe não excluída), por nome; <c>[]</c> sem equipe.
    /// Para o gerente, todas as equipes do membro, e não só as que ele gerencia.
    /// </summary>
    [JsonPropertyName("teams")]
    public List<TeamRef> Teams { get; set; } = new();

    /// <summary>
    /// Motivo principal do dia (<see cref="Pontua.DTO.Punches.DayIssues"/>, prioridade pending &gt; incomplete &gt;
    /// missing): <c>pending</c> (alguma marcação aguardando aprovação, inclusive hoje), <c>incomplete</c> (dia
    /// passado com número ímpar de marcações válidas/aprovadas) ou <c>missing</c> (dia útil passado sem marcação
    /// efetiva). O membro aparece no máximo uma vez por dia; hoje só aparece como <c>pending</c>.
    /// </summary>
    [JsonPropertyName("situation")]
    public string Situation { get; set; } = string.Empty;

    [JsonPropertyName("isWorkDay")]
    public bool IsWorkDay { get; set; }

    /// <summary>Marcações do dia por horário, com tipo, status, justificativa e motivo da pendência.</summary>
    [JsonPropertyName("punches")]
    public List<PunchInfo> Punches { get; set; } = new();

    /// <summary>
    /// Pedido de justificativa do dia aguardando aprovação (012), ou nulo. Com pedido, o dia aparece como
    /// <c>pending</c> mesmo sem marcações pendentes.
    /// </summary>
    [JsonPropertyName("justification")]
    public Pontua.DTO.Justifications.DayJustificationInfo? Justification { get; set; }
}
