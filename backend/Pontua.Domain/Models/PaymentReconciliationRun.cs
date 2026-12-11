using Pontua.Domain.Enums;

namespace Pontua.Domain.Models;

/// <summary>
/// Rodada da conciliação em segundo plano (008, R-05). Só contadores — sem ids do provedor nem dados pessoais. A
/// diária tem <see cref="RunDate"/> único (roda uma vez por dia mesmo após reinício).
/// </summary>
public class PaymentReconciliationRun
{
    public long PaymentReconciliationRunId { get; set; }
    public PaymentReconciliationRunKind Kind { get; set; }

    /// <summary>Dia (UTC) da rotina diária; nulo nas frequentes.</summary>
    public DateOnly? RunDate { get; set; }

    public DateTime StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public int ItemsChecked { get; set; }
    public int ItemsChanged { get; set; }
    public int ItemsFailed { get; set; }
}
