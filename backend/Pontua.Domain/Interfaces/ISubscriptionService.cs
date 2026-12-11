using Pontua.Domain.Models;
using Pontua.DTO.Billing;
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
    /// Troca de plano pelo responsável (403 para os demais): upgrade e mensal → anual valem já com o simulado ou com o
    /// cartão aprovado na hora (008, <c>applied</c>), ou ficam <c>pending</c> até a confirmação (PIX/boleto, cartão em
    /// análise). Sem dados de cobrança → 422 <c>billing_profile_required</c>; cartão recusado → 402
    /// <c>payment_refused</c>; dados do cartão rejeitados → 400 <c>card_invalid</c>; mesma tentativa pendente → 409
    /// <c>payment_pending</c>; provedor fora ou desligado → 503 <c>payment_unavailable</c>. Downgrade e anual → mensal
    /// ficam agendados para o fim do período se a empresa cabe no destino (senão 422 <c>plan_downgrade_blocked</c> com
    /// <c>gap</c>); mesmo plano → 400.
    /// </summary>
    Task<PaymentCheckoutResult> ChangeAsync(long companyId, long userId, PlanChangeInsertInfo info);

    /// <summary>Cancela a troca agendada (só o responsável); sem agendamento → sem efeito.</summary>
    Task CancelScheduledAsync(long companyId, long userId);

    /// <summary>
    /// Aplica a tentativa de troca confirmada (005): vigência nova a partir de <paramref name="at"/>, cancela o
    /// agendamento, liga a assinatura do provedor, grava <c>Upgrade</c>/<c>PeriodChange</c> com <c>payment_id</c> e, se
    /// bloqueada, desbloqueia. Exige a assinatura travada; as chamadas ao provedor (cancelar a assinatura anterior,
    /// alinhar o vencimento) ficam para depois do commit. 008 (R-04): só aplica quem marca <c>applied_at</c>
    /// (<c>UPDATE … WHERE applied_at IS NULL</c>); já aplicada → <c>false</c>, sem efeito.
    /// </summary>
    Task<bool> ActivateChangeAsync(CompanySubscription subscription, Payment payment, DateTime at);

    /// <summary>
    /// Aplica a renovação confirmada (US2): vigência a partir do <c>period_start</c> da cobrança (fim da anterior —
    /// atraso não estende), <c>Renewal</c> (ou <c>DowngradeApplied</c> quando a cobrança é do plano agendado) no
    /// histórico e desbloqueio (<c>Unblocked</c>). Exige a assinatura travada. 008 (R-04): só aplica quem marca
    /// <c>applied_at</c>; já aplicada → <c>false</c>.
    /// </summary>
    Task<bool> ApplyRenewalAsync(CompanySubscription subscription, Payment payment, DateTime at);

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

    /// <summary>
    /// Troca o meio das renovações (FR-004, só o responsável; permitido no bloqueio). Com <c>creditCard</c> (008, R-01)
    /// troca o cartão das renovações no provedor: recusado → 402, rejeitado → 400 <c>card_invalid</c>. Grátis ou sem
    /// assinatura no provedor → 422.
    /// </summary>
    Task ChangePaymentMethodAsync(long companyId, long userId, PaymentMethodInsertInfo info);

    /// <summary>
    /// Prévia da troca (008, R-03; <c>GET plan/preview</c>, só o responsável): preço cheio, crédito proporcional, total,
    /// mínimo aplicado e quando vale. Só informativa: <see cref="ChangeAsync"/> recalcula. Inválido ou igual → 400.
    /// </summary>
    Task<PlanPreviewInfo> PreviewAsync(long companyId, long userId, string? plan, string? billingPeriod);

    /// <summary>
    /// Cliente da empresa no provedor (cria se faltar, com as notificações do provedor desligadas — R-06). Sem dados de
    /// cobrança → <c>billing_profile_required</c>; recusado pelo provedor → <c>payer_invalid</c>. Fora de transação.
    /// </summary>
    Task<string> EnsureCustomerAsync(long companyId);

    /// <summary>
    /// Rotina diária (R-06): desliga as notificações do provedor de cliente que ainda as tenha. <c>true</c> se desligou.
    /// </summary>
    Task<bool> EnsureProviderNotificationsDisabledAsync(long companyId);

    /// <summary>Histórico de trocas (só o responsável), mais recentes primeiro, no máximo 50.</summary>
    Task<List<PlanChangeInfo>> ListHistoryAsync(long companyId, long userId);

    // ---------- Conciliação (008, R-05/R-07) ----------

    /// <summary>Aplica a virada de período pendente da empresa (transação com a trava). <c>true</c> se algo mudou.</summary>
    Task<bool> RunTurnoverAsync(long companyId);

    /// <summary>
    /// Confere valor e vencimento da assinatura no provedor e realinha (<c>UpdateSubscriptionAsync</c>) se divergirem.
    /// Desligado, simulado, Grátis ou sem assinatura → <c>false</c>.
    /// </summary>
    Task<bool> ReconcileProviderSubscriptionAsync(long companyId);

    /// <summary>
    /// Executa o cancelamento pendente da assinatura no provedor (<c>provider_cancel_pending_at</c>, R-07) e limpa a
    /// marca. Desligado → <c>false</c> (fica para depois); falha do provedor → lança (o runner conta e repete).
    /// </summary>
    Task<bool> ExecutePendingProviderCancelAsync(long companyId);

    /// <summary>
    /// Tentativa de troca pendente sem cobrança no provedor: com assinatura, associa a 1ª cobrança e aplica pelo ponto
    /// único; sem assinatura, encerra como cancelada. <c>true</c> se mudou.
    /// </summary>
    Task<bool> ResolveUnlinkedAttemptAsync(long paymentId);
}
