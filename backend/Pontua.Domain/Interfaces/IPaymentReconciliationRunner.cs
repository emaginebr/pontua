using Pontua.Domain.Models;

namespace Pontua.Domain.Interfaces;

/// <summary>
/// Conciliação em segundo plano (008, R-05), chamada pelo worker a cada rodada (já dentro da trava entre réplicas).
/// Cada item roda em escopo de DI próprio e com <c>try/catch</c> próprio: um erro não para os outros.
/// </summary>
public interface IPaymentReconciliationRunner
{
    /// <summary>
    /// Rodada frequente: cobranças abertas não consultadas há <c>Payments:ReconciliationPendingAgeMinutes</c> →
    /// <see cref="IPaymentEventService.ApplyAsync"/>; tentativas sem cobrança no provedor; cancelamentos pendentes no
    /// provedor (R-07). Pagamento desligado → nada no provedor. Grava os contadores da rodada.
    /// </summary>
    Task<PaymentReconciliationRun> RunFrequentAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Rotina diária (a partir de <c>Payments:DailyRunHourUtc</c>, uma vez por dia — <c>TryStartDailyRunAsync</c>):
    /// viradas pendentes (local, sempre); com o pagamento ligado, renovações sem registro e valor/vencimento divergentes
    /// das assinaturas; limpeza das rodadas frequentes com mais de 30 dias. <c>null</c> = não era hora ou já rodou hoje.
    /// </summary>
    Task<PaymentReconciliationRun?> RunDailyAsync(CancellationToken cancellationToken = default);
}
