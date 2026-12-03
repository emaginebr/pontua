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
    Renewal = 6,

    /// <summary>Empresa bloqueada por falta de pagamento (005, R-06).</summary>
    Blocked = 7,

    /// <summary>Bloqueio encerrado: pagamento confirmado ou downgrade para o Grátis (005, R-06).</summary>
    Unblocked = 8
}
