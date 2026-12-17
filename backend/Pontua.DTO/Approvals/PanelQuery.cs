using System.Text.Json.Serialization;
using Pontua.DTO.Common;

namespace Pontua.DTO.Approvals;

/// <summary>
/// Filtro do painel de pendências (FR-023): intervalo (<see cref="DateRangeQuery"/>), situação
/// (<c>all</c> padrão, <c>missing</c>, <c>pending</c> ou <c>incomplete</c> — o motivo principal do dia, ver
/// <see cref="Pontua.DTO.Punches.DayIssues"/>), cargo (cargo vigente do membro em cada dia) e equipe
/// (colaboradores atuais da equipe).
/// </summary>
public class PanelQuery : DateRangeQuery
{
    public const string TYPE_ALL = "all";
    public const string TYPE_MISSING = "missing";
    public const string TYPE_PENDING = "pending";
    public const string TYPE_INCOMPLETE = "incomplete";

    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("positionId")]
    public long? PositionId { get; set; }

    [JsonPropertyName("teamId")]
    public long? TeamId { get; set; }
}
