using System.Text.Json.Serialization;

namespace Pontua.DTO.Justifications;

/// <summary>Justificativa de um dia (contracts/api.md › 1). Enums como string camelCase.</summary>
public class DayJustificationInfo
{
    public const string TYPE_DAY_OFF = "dayOff";
    public const string TYPE_HOLIDAY = "holiday";
    public const string TYPE_MEDICAL = "medical";

    public const string STATUS_PENDING = "pending";
    public const string STATUS_APPROVED = "approved";
    public const string STATUS_REJECTED = "rejected";
    public const string STATUS_CANCELLED = "cancelled";

    [JsonPropertyName("justificationId")]
    public long JustificationId { get; set; }

    [JsonPropertyName("memberId")]
    public long MemberId { get; set; }

    /// <summary>Dia local da empresa (<c>yyyy-MM-dd</c>).</summary>
    [JsonPropertyName("date")]
    public DateOnly Date { get; set; }

    /// <summary><c>dayOff</c>, <c>holiday</c> ou <c>medical</c>.</summary>
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    /// <summary><c>pending</c>, <c>approved</c>, <c>rejected</c> ou <c>cancelled</c>.</summary>
    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("note")]
    public string? Note { get; set; }

    /// <summary>Início da parte do dia justificada (<c>HH:mm</c>, 013); nulo = dia inteiro.</summary>
    [JsonPropertyName("startTime")]
    public TimeOnly? StartTime { get; set; }

    /// <summary>Fim da parte do dia justificada (<c>HH:mm</c>, 013); nulo = dia inteiro.</summary>
    [JsonPropertyName("endTime")]
    public TimeOnly? EndTime { get; set; }

    /// <summary>Duração do intervalo em minutos (013); nulo = dia inteiro.</summary>
    [JsonPropertyName("partialMinutes")]
    public int? PartialMinutes { get; set; }

    [JsonPropertyName("createdBy")]
    public MemberRef CreatedBy { get; set; } = new();

    /// <summary>Instante UTC do registro.</summary>
    [JsonPropertyName("createdAt")]
    public DateTime CreatedAt { get; set; }

    /// <summary>Quem aprovou, recusou, cancelou ou removeu; nulo enquanto aguarda.</summary>
    [JsonPropertyName("reviewedBy")]
    public MemberRef? ReviewedBy { get; set; }

    [JsonPropertyName("reviewedAt")]
    public DateTime? ReviewedAt { get; set; }

    [JsonPropertyName("reviewNote")]
    public string? ReviewNote { get; set; }
}
