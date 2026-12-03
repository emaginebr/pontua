using System.Text.Json.Serialization;
using Pontua.DTO.Schedules;

namespace Pontua.DTO.Positions;

/// <summary>Cargo com a jornada vigente hoje e o número de membros ativos nele hoje.</summary>
public class PositionInfo
{
    [JsonPropertyName("positionId")]
    public long PositionId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("activeMembers")]
    public int ActiveMembers { get; set; }

    /// <summary>
    /// Data em que o cargo foi arquivado (<c>YYYY-MM-DD</c> no fuso da empresa); <c>null</c> = ativo. Sempre serializado.
    /// </summary>
    [JsonPropertyName("archivedAt")]
    public DateOnly? ArchivedAt { get; set; }

    /// <summary>
    /// Algum membro já esteve no cargo em qualquer data (<c>member_positions</c>): o cargo não pode ser excluído (409),
    /// só arquivado. O app mostra "Excluir" só quando <c>false</c>.
    /// </summary>
    [JsonPropertyName("hasMemberHistory")]
    public bool HasMemberHistory { get; set; }

    /// <summary>A versão de jornada vigente hoje registra ponto (<c>true</c> se não houver versão vigente).</summary>
    [JsonPropertyName("recordsPunches")]
    public bool RecordsPunches { get; set; } = true;

    /// <summary>Versão vigente hoje (nula só se todas as versões começarem no futuro).</summary>
    [JsonPropertyName("currentSchedule")]
    public ScheduleInfo? CurrentSchedule { get; set; }

    /// <summary>Todas as versões, da mais recente para a mais antiga — só no detalhe (<c>GET .../positions/{id}</c>).</summary>
    [JsonPropertyName("scheduleHistory")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<ScheduleInfo>? ScheduleHistory { get; set; }
}
