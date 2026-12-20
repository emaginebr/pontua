namespace Pontua.Domain.Models;

/// <summary>Avaliação de um dia de um membro (R-07, R-09) — objeto calculado, não persistido.</summary>
public sealed class DayEvaluation
{
    public DateOnly Date { get; init; }

    /// <summary>Jornada vigente no dia (nula se o membro não tinha jornada).</summary>
    public ResolvedSchedule? Schedule { get; init; }

    public bool IsWorkDay { get; init; }

    /// <summary><c>false</c> quando o cargo do membro não registra ponto no dia (R-02): não útil, previsto 0, nunca <c>missing</c>.</summary>
    public bool RecordsPunches { get; init; } = true;

    /// <summary>
    /// O previsto do dia conta: o dia não é posterior a hoje e o membro estava ativo nele. Quando <c>false</c>,
    /// <see cref="ExpectedMinutes"/> é 0 e o dia não é <see cref="Missing"/> (R-09, atualização).
    /// </summary>
    public bool CountsExpected { get; init; } = true;

    public int ExpectedMinutes { get; init; }
    public int WorkedMinutes { get; init; }
    public int BalanceMinutes => WorkedMinutes - ExpectedMinutes;

    /// <summary>Número ímpar de marcações que contam: a última sem par é ignorada no total.</summary>
    public bool Incomplete { get; init; }

    /// <summary>Dia útil, com previsto que conta, sem nenhuma marcação efetiva.</summary>
    public bool Missing { get; init; }

    /// <summary>Alguma marcação aguardando aprovação ou pedido de justificativa aguardando (012).</summary>
    public bool HasPending { get; init; }

    /// <summary>
    /// Justificativa ativa do dia (aguardando ou aprovada, 012) ou nula. Aprovada abona o dia: previsto 0, nunca
    /// <see cref="Missing"/> nem <see cref="Incomplete"/>; as horas registradas continuam em <see cref="WorkedMinutes"/>.
    /// </summary>
    public DayJustification? Justification { get; init; }

    /// <summary>Previsto abonado pela justificativa aprovada (carga diária que deixou de contar; 0 sem abono).</summary>
    public int JustifiedMinutes { get; init; }

    /// <summary>
    /// Feriado do dia para o membro (014) ou nulo. Dia não útil, previsto 0, nunca <see cref="Missing"/> nem
    /// <see cref="Incomplete"/>; a carga diária da jornada vai para <see cref="JustifiedMinutes"/> (abono semanal).
    /// </summary>
    public HolidayRef? Holiday { get; init; }

    public bool IsJustified => Justification is { Status: Enums.JustificationStatus.Approved };

    /// <summary>Todas as marcações do dia (todos os status), por horário, com o período associado.</summary>
    public IReadOnlyList<EvaluatedPunch> Punches { get; init; } = Array.Empty<EvaluatedPunch>();

    /// <summary>Períodos da jornada do dia com a marcação efetiva associada (ou nula).</summary>
    public IReadOnlyList<PeriodSlot> Periods { get; init; } = Array.Empty<PeriodSlot>();
}

/// <summary>Marcação do dia com o período calculado; <see cref="Period"/> nulo = extra ou não efetiva.</summary>
public sealed record EvaluatedPunch(Punch Punch, ResolvedPeriod? Period);

public sealed record PeriodSlot(ResolvedPeriod Period, Punch? Punch);
