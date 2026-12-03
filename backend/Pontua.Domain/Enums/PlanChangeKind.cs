namespace Pontua.Domain.Enums;

/// <summary>Tipo de registro no histórico de trocas de plano (<c>plan_changes.kind</c>, FR-004).</summary>
public enum PlanChangeKind : short
{
    Initial = 0,
    Upgrade = 1,
    PeriodChange = 2,
    DowngradeScheduled = 3,
    DowngradeCanceled = 4,
    DowngradeApplied = 5,
    Renewal = 6
}
