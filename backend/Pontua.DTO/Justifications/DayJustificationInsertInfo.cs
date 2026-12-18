using System.Text.Json.Serialization;

namespace Pontua.DTO.Justifications;

/// <summary>Registro de justificativa de um dia (contracts/api.md › 2): data, tipo, observação opcional (≤ 500) e, na 013, intervalo opcional.</summary>
public class DayJustificationInsertInfo
{
    public const int NOTE_MAX_LENGTH = 500;

    /// <summary>Dia local na empresa (<c>yyyy-MM-dd</c>).</summary>
    [JsonPropertyName("date")]
    public DateOnly? Date { get; set; }

    /// <summary><c>dayOff</c>, <c>holiday</c> ou <c>medical</c>.</summary>
    [JsonPropertyName("type")]
    public string? Type { get; set; }

    /// <summary>Observação opcional (até 500 caracteres, sem contar espaços nas pontas).</summary>
    [JsonPropertyName("note")]
    public string? Note { get; set; }

    /// <summary>Início da parte do dia justificada (<c>HH:mm</c>, 013). Nulo junto com <see cref="EndTime"/> = dia inteiro.</summary>
    [JsonPropertyName("startTime")]
    public TimeOnly? StartTime { get; set; }

    /// <summary>Fim da parte do dia justificada (<c>HH:mm</c>, 013), depois de <see cref="StartTime"/>.</summary>
    [JsonPropertyName("endTime")]
    public TimeOnly? EndTime { get; set; }
}
