namespace Pontua.Domain.Enums;

/// <summary>Tipo da rodada de conciliação (008, R-05, <c>payment_reconciliation_runs.kind</c>).</summary>
public enum PaymentReconciliationRunKind : short
{
    /// <summary>A cada <c>Payments:ReconciliationIntervalMinutes</c>: cobranças abertas.</summary>
    Frequent = 1,

    /// <summary>Uma vez por dia (a partir de <c>Payments:DailyRunHourUtc</c>): renovações, valores e notificações.</summary>
    Daily = 2
}
