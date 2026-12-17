using Pontua.Domain.Models;
using Pontua.DTO.Punches;

namespace Pontua.Domain.Services;

/// <summary>
/// Regra única de "dia com pendência" (research R-02 da 011), usada pelo histórico (<c>issue</c> e
/// <c>filter=issues</c>), pelo painel de pendências (<c>situation</c>) e pela visão de equipes (<c>pendingDays</c>).
/// Fica fora do <see cref="DayEvaluator"/> porque depende de "hoje", que o avaliador não recebe.
/// </summary>
public static class DayIssueClassifier
{
    /// <summary>Quantidade de dias passados da janela de pendências (R-04): <c>[hoje − 30, hoje − 1]</c>.</summary>
    public const int WINDOW_DAYS = 30;

    /// <summary>
    /// Motivo principal do dia ou <c>null</c>, com prioridade:
    /// <see cref="DayIssues.PENDING"/> (<see cref="DayEvaluation.HasPending"/>, inclusive hoje) &gt;
    /// <see cref="DayIssues.INCOMPLETE"/> (antes de hoje, previsto conta e <see cref="DayEvaluation.Incomplete"/>) &gt;
    /// <see cref="DayIssues.MISSING"/> (antes de hoje e <see cref="DayEvaluation.Missing"/>).
    /// Hoje nunca é incompleto nem sem marcação: o dia ainda está em curso.
    /// </summary>
    /// <param name="day">Avaliação do dia (<see cref="DayEvaluator.Evaluate"/>).</param>
    /// <param name="today">Data local de hoje no fuso da empresa.</param>
    public static string? Classify(DayEvaluation day, DateOnly today)
    {
        if (day.HasPending)
            return DayIssues.PENDING;
        if (day.Date < today && day.CountsExpected && day.Incomplete)
            return DayIssues.INCOMPLETE;
        if (day.Date < today && day.Missing)
            return DayIssues.MISSING;
        return null;
    }

    /// <summary>Janela de pendências (R-04): <c>[hoje − 30, hoje − 1]</c>, inclusiva, no fuso da empresa.</summary>
    public static DateRange Window(DateOnly today) => new(today.AddDays(-WINDOW_DAYS), today.AddDays(-1));
}
