using System.Text.Json.Serialization;

namespace Pontua.DTO.Punches;

/// <summary>Histórico de um dia do membro. Dias sem marcação também aparecem (<c>punches: []</c>).</summary>
public class DayRecord
{
    [JsonPropertyName("date")]
    public DateOnly Date { get; set; }

    [JsonPropertyName("isWorkDay")]
    public bool IsWorkDay { get; set; }

    /// <summary><c>false</c> quando o cargo do membro não registra ponto no dia (não útil, previsto 0).</summary>
    [JsonPropertyName("recordsPunches")]
    public bool RecordsPunches { get; set; } = true;

    [JsonPropertyName("expectedMinutes")]
    public int ExpectedMinutes { get; set; }

    [JsonPropertyName("workedMinutes")]
    public int WorkedMinutes { get; set; }

    [JsonPropertyName("balanceMinutes")]
    public int BalanceMinutes { get; set; }

    [JsonPropertyName("incomplete")]
    public bool Incomplete { get; set; }

    [JsonPropertyName("hasPending")]
    public bool HasPending { get; set; }

    /// <summary>
    /// Motivo principal da pendência do dia (<see cref="DayIssues"/>): <c>pending</c>, <c>incomplete</c>,
    /// <c>missing</c> ou <c>null</c> (sem pendência). Prioridade pending &gt; incomplete &gt; missing; hoje só pode
    /// ser <c>pending</c>.
    /// </summary>
    [JsonPropertyName("issue")]
    public string? Issue { get; set; }

    [JsonPropertyName("periods")]
    public List<DayPeriodInfo> Periods { get; set; } = new();

    /// <summary>Todas as marcações do dia, de todos os status, ordenadas por horário.</summary>
    [JsonPropertyName("punches")]
    public List<PunchInfo> Punches { get; set; } = new();

    /// <summary>
    /// Justificativa do dia (012): a ativa (<c>pending</c>/<c>approved</c>) ou, sem ativa, a última <c>rejected</c>;
    /// nula se não houver.
    /// </summary>
    [JsonPropertyName("justification")]
    public Pontua.DTO.Justifications.DayJustificationInfo? Justification { get; set; }

    /// <summary>
    /// Feriado que vale para o membro no dia (014) ou <c>null</c>. Com feriado o dia não é útil
    /// (<c>isWorkDay=false</c>, <c>expectedMinutes=0</c>) e não tem pendência, salvo marcação aguardando aprovação.
    /// </summary>
    [JsonPropertyName("holiday")]
    public Pontua.DTO.Holidays.DayHolidayInfo? Holiday { get; set; }
}

/// <summary>Período previsto do dia com a marcação efetiva associada (nula se ainda não marcado).</summary>
public class DayPeriodInfo
{
    [JsonPropertyName("sequence")]
    public int Sequence { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("expectedTime")]
    public TimeOnly? ExpectedTime { get; set; }

    [JsonPropertyName("punchId")]
    public long? PunchId { get; set; }
}
