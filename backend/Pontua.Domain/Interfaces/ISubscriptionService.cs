using Pontua.Domain.Models;
using Pontua.DTO.Plans;

namespace Pontua.Domain.Interfaces;

/// <summary>Assinatura da empresa: plano vigente, virada de período, troca de plano e histórico (004).</summary>
public interface ISubscriptionService
{
    /// <summary>Cria a assinatura Grátis e o registro <c>Initial</c> (participa da transação corrente, se houver).</summary>
    Task<CompanySubscription> CreateFreeAsync(long companyId, DateTime utcNow, long? userId = null);

    /// <summary>
    /// Trava a assinatura (<c>FOR UPDATE</c>) e aplica a virada de período pendente (R-03/R-04). Exige transação aberta.
    /// Empresa sem assinatura ganha a Grátis.
    /// </summary>
    Task<CompanySubscription> LockCurrentAsync(long companyId);

    /// <summary>
    /// Virada de período preguiçosa (R-03): enquanto <c>current_period_end ≤ agora</c>, aplica a troca agendada ou
    /// renova, gravando cada passo em <c>plan_changes</c>. Deve ser chamada com a assinatura travada. Devolve se mudou.
    /// </summary>
    Task<bool> EnsureCurrentAsync(CompanySubscription subscription, DateTime utcNow);

    /// <summary>Membros ativos, vagas reservadas em convites ativos, equipes não excluídas e cargos não arquivados (R-06, R-13).</summary>
    Task<PlanUsage> GetUsageAsync(long companyId, long? excludeInvitationId = null);

    /// <summary>Limites efetivos: mínimo entre o plano atual e o agendado (FR-017); nulo = ilimitado.</summary>
    PlanLimits EffectiveLimits(CompanySubscription subscription);

    /// <summary>
    /// Resumo do plano para <c>CompanyInfo.plan</c> (aplica a virada de período antes). Com
    /// <paramref name="isOwner"/>, inclui a contratação/troca pendente ou vencida (<c>pendingPayment</c>, 006) lida do
    /// banco; senão <c>pendingPayment</c> fica nulo.
    /// </summary>
    Task<CompanyPlanSummary> GetSummaryAsync(long companyId, bool isOwner = false);

    /// <summary>Catálogo, assinatura e uso; membro ativo (sem vínculo → 404).</summary>
    Task<PlanOverview> GetOverviewAsync(long companyId, long userId);

    /// <summary>
    /// Troca de plano pelo responsável (403 para os demais): upgrade e mensal → anual valem já com o simulado
    /// (recusado → 422 <c>payment_declined</c>) ou ficam <c>pending</c> até a confirmação com o provedor real (005;
    /// sem dados de cobrança → 422 <c>billing_profile_required</c>; provedor fora → 503); downgrade e anual → mensal ficam agendados para o fim do período se a
    /// empresa cabe no destino (senão 422 <c>plan_downgrade_blocked</c> com <c>gap</c>); mesmo plano → 400.
    /// </summary>
    Task<PlanChangeResult> ChangeAsync(long companyId, long userId, PlanChangeInsertInfo info);

    /// <summary>Cancela a troca agendada (só o responsável); sem agendamento → sem efeito.</summary>
    Task CancelScheduledAsync(long companyId, long userId);

    /// <summary>
    /// Aplica a tentativa de troca confirmada (005): vigência nova a partir de <paramref name="at"/>, cancela o
    /// agendamento, liga a assinatura do provedor, grava <c>Upgrade</c>/<c>PeriodChange</c> com <c>payment_id</c> e, se
    /// bloqueada, desbloqueia. Exige a assinatura travada; as chamadas ao provedor (cancelar a assinatura anterior,
    /// alinhar o vencimento) ficam para depois do commit.
    /// </summary>
    Task ActivateChangeAsync(CompanySubscription subscription, Payment payment, DateTime at);

    /// <summary>
    /// Aplica a renovação confirmada (US2): vigência a partir do <c>period_start</c> da cobrança (fim da anterior —
    /// atraso não estende), <c>Renewal</c> (ou <c>DowngradeApplied</c> quando a cobrança é do plano agendado) no
    /// histórico e desbloqueio (<c>Unblocked</c>). Exige a assinatura travada.
    /// </summary>
    Task ApplyRenewalAsync(CompanySubscription subscription, Payment payment, DateTime at);

    /// <summary>Renovação paga antes do fim da vigência: marca confirmada; a virada aplica (US2).</summary>
    Task ConfirmPrepaidAsync(Payment payment, DateTime at);

    /// <summary>
    /// Bloqueia por falta de pagamento (US3, R-06) desde <paramref name="at"/>, com <c>Blocked</c> no histórico. Grátis
    /// ou já bloqueada → sem efeito (<c>false</c>). Exige a assinatura travada.
    /// </summary>
    Task<bool> BlockAsync(CompanySubscription subscription, long? paymentId, DateTime at);

    /// <summary>
    /// Início do bloqueio da empresa, ou nulo (US3). Uma leitura indexada; com a vigência vencida aplica antes a virada
    /// preguiçosa (que pode bloquear).
    /// </summary>
    Task<DateTime?> GetBlockedAtAsync(long companyId);

    /// <summary>Troca o meio das renovações (FR-004, só o responsável; permitido no bloqueio). Grátis → 422.</summary>
    Task ChangePaymentMethodAsync(long companyId, long userId, PaymentMethodInsertInfo info);

    /// <summary>Histórico de trocas (só o responsável), mais recentes primeiro, no máximo 50.</summary>
    Task<List<PlanChangeInfo>> ListHistoryAsync(long companyId, long userId);
}
