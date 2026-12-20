using Pontua.Domain.Enums;

namespace Pontua.Domain.Models;

/// <summary>
/// Jornada efetiva de um membro numa data (R-08) — objeto calculado, não persistido.
/// </summary>
public sealed class ResolvedSchedule
{
    public DateOnly Date { get; init; }

    /// <summary>Versão de jornada aplicada (do membro ou do cargo).</summary>
    public long ScheduleId { get; init; }

    /// <summary>Cargo do membro na data (nulo se ele não tinha cargo).</summary>
    public long? PositionId { get; init; }

    /// <summary><c>true</c> quando a versão aplicada é a jornada própria do membro.</summary>
    public bool IsMemberSchedule { get; init; }

    public ScheduleMode Mode { get; init; }

    /// <summary>
    /// <c>false</c> quando o cargo vigente no dia não registra ponto (R-01): dia não útil, sem períodos e carga 0; a
    /// jornada própria do membro é ignorada.
    /// </summary>
    public bool RecordsPunches { get; init; } = true;
    public bool IsWorkDay { get; init; }

    /// <summary>
    /// Carga diária prevista; 0 em dia não útil pela jornada. Em feriado (<see cref="Holiday"/>) é preservada: é a
    /// carga que o dia teria, abonada no saldo semanal (014, R-02).
    /// </summary>
    public int DailyMinutes { get; init; }

    public int WeeklyMinutes { get; init; }

    /// <summary>Períodos do dia, ordenados por sequência; vazio em dia não útil.</summary>
    public IReadOnlyList<ResolvedPeriod> Periods { get; init; } = Array.Empty<ResolvedPeriod>();

    /// <summary>
    /// Feriado que vale para o membro no dia (014, R-01) ou nulo. Com feriado o dia não é útil
    /// (<see cref="IsWorkDay"/> = <c>false</c>, sem períodos) e <see cref="DailyMinutes"/> mantém a carga da jornada.
    /// </summary>
    public HolidayRef? Holiday { get; init; }

    /// <summary>Cópia com o feriado aplicado: dia não útil, sem períodos, mesma carga diária.</summary>
    public ResolvedSchedule WithHoliday(HolidayRef holiday) => new()
    {
        Date = Date,
        ScheduleId = ScheduleId,
        PositionId = PositionId,
        IsMemberSchedule = IsMemberSchedule,
        Mode = Mode,
        RecordsPunches = RecordsPunches,
        IsWorkDay = false,
        DailyMinutes = DailyMinutes,
        WeeklyMinutes = WeeklyMinutes,
        Periods = Array.Empty<ResolvedPeriod>(),
        Holiday = holiday
    };
}

public sealed record ResolvedPeriod(int Sequence, string Name, TimeOnly? ExpectedTime);
