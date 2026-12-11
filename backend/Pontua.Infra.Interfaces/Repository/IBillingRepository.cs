namespace Pontua.Infra.Interfaces.Repository;

/// <summary>
/// Dados de cobrança, cobranças, avisos do provedor (005, data-model.md), cartão salvo e rodadas de conciliação (008).
/// As leituras "para alteração" devolvem a entidade rastreada e relida do banco (use depois de travar a assinatura, R-04).
/// </summary>
public interface IBillingRepository<TProfile, TPayment, TEvent, TSavedCard, TReconciliationRun>
    where TProfile : class
    where TPayment : class
    where TEvent : class
    where TSavedCard : class
    where TReconciliationRun : class
{
    // ---------- Dados de cobrança ----------

    /// <summary>Perfil da empresa (rastreado) ou nulo.</summary>
    Task<TProfile?> GetProfileAsync(long companyId);

    /// <summary>Existe perfil de cobrança para a empresa.</summary>
    Task<bool> HasProfileAsync(long companyId);

    /// <summary>Insere; perfil duplicado da empresa → <see cref="UniqueConstraintViolationException"/>.</summary>
    Task<TProfile> InsertProfileAsync(TProfile profile);

    Task<TProfile> UpdateProfileAsync(TProfile profile);

    // ---------- Cobranças ----------

    /// <summary>Cobrança relida do banco e rastreada (para alteração) ou nula.</summary>
    Task<TPayment?> GetPaymentAsync(long paymentId);

    /// <summary>Cobrança pelo id no provedor (<c>pay_…</c>), relida e rastreada, ou nula.</summary>
    Task<TPayment?> GetPaymentByProviderIdAsync(string providerPaymentId);

    /// <summary>Tentativas de troca (<c>contract</c>/<c>change</c>) pendentes da empresa, rastreadas (no máximo uma — FR-007).</summary>
    Task<List<TPayment>> ListPendingChangeAttemptsAsync(long companyId);

    /// <summary>Renovação pendente ou vencida mais recente (rastreada) ou nula.</summary>
    Task<TPayment?> GetOpenRenewalAsync(long companyId);

    /// <summary>Renovações pendentes ou vencidas (rastreadas).</summary>
    Task<List<TPayment>> ListOpenRenewalsAsync(long companyId);

    /// <summary>
    /// Renovação já confirmada cuja vigência começa em <paramref name="periodStart"/> (paga antes do fim da vigência —
    /// aplicada na virada), rastreada, ou nula.
    /// </summary>
    Task<TPayment?> GetConfirmedRenewalStartingAtAsync(long companyId, DateTime periodStart);

    /// <summary>
    /// Cobrança <c>Confirmed</c> que abriu a vigência iniciada em <paramref name="periodStart"/> (troca ou renovação),
    /// sem rastreamento, ou nula — base do crédito proporcional (008, R-03).
    /// </summary>
    Task<TPayment?> GetConfirmedPaymentOpeningPeriodAsync(long companyId, DateTime periodStart);

    /// <summary>Cobrança pendente ou vencida mais recente (troca ou renovação), sem rastreamento, ou nula.</summary>
    Task<TPayment?> GetOpenPaymentAsync(long companyId);

    /// <summary>
    /// Tentativa de troca (<c>contract</c>/<c>change</c>) pendente ou vencida mais recente, sem rastreamento, ou nula
    /// (006, resumo do plano do responsável). Uma consulta indexada, sem chamar o provedor.
    /// </summary>
    Task<TPayment?> GetOpenChangeAttemptAsync(long companyId);

    /// <summary>Cobranças pendentes ou vencidas com id no provedor, sem rastreamento (reconciliação, R-05).</summary>
    Task<List<TPayment>> ListOpenPaymentsAsync(long companyId);

    /// <summary>Cobranças da empresa, mais recentes primeiro, no máximo <paramref name="take"/>.</summary>
    Task<List<TPayment>> ListPaymentsAsync(long companyId, int take);

    /// <summary>
    /// Insere; segunda tentativa de troca pendente (<c>ix_payments_company_pending_change</c>) ou
    /// <c>provider_payment_id</c> repetido → <see cref="UniqueConstraintViolationException"/> (o chamador faz rollback).
    /// </summary>
    Task<TPayment> InsertPaymentAsync(TPayment payment);

    Task<TPayment> UpdatePaymentAsync(TPayment payment);

    /// <summary>
    /// Ponto único de aplicação (008, R-04): <c>UPDATE payments SET applied_at = @appliedAt, status = Confirmed,
    /// confirmed_at = coalesce(confirmed_at, @appliedAt) WHERE payment_id = @id AND applied_at IS NULL</c>. <c>true</c> = esta
    /// chamada aplicou; <c>false</c> = já estava aplicada (ou não existe). Atualiza a cópia rastreada, se houver.
    /// </summary>
    Task<bool> TryMarkAppliedAsync(long paymentId, DateTime appliedAt);

    /// <summary>
    /// Cobranças <c>Pending</c>/<c>Overdue</c> com id no provedor cuja última consulta é anterior a
    /// <paramref name="syncedBefore"/> (ou nunca consultadas), mais antigas primeiro, no máximo <paramref name="take"/>,
    /// sem rastreamento (conciliação, R-05).
    /// </summary>
    Task<List<TPayment>> ListPaymentsToReconcileAsync(DateTime syncedBefore, int take);

    /// <summary>
    /// Tentativas de troca <c>Pending</c> sem cobrança no provedor criadas antes de <paramref name="createdBefore"/>
    /// (cartão interrompido entre gravar a tentativa e ligar a cobrança), sem rastreamento.
    /// </summary>
    Task<List<TPayment>> ListUnlinkedChangeAttemptsAsync(DateTime createdBefore, int take);

    // ---------- Avisos do provedor ----------

    /// <summary>
    /// Grava o aviso. Id já recebido (índice único em <c>provider_event_id</c>) → <c>false</c>; a transação do
    /// PostgreSQL fica abortada e o chamador DEVE fazer rollback.
    /// </summary>
    Task<bool> TryInsertEventAsync(TEvent webhookEvent);

    /// <summary>
    /// Empresas com cliente no provedor ainda sem as notificações do provedor desligadas
    /// (<c>provider_notifications_disabled_at</c> nulo — 008, R-06), no máximo <paramref name="take"/>.
    /// </summary>
    Task<List<long>> ListCompanyIdsWithProviderNotificationsPendingAsync(int take);

    Task UpdateEventAsync(TEvent webhookEvent);

    // ---------- Cartão salvo (008, R-10) ----------

    /// <summary>Cartão salvo da empresa (rastreado) ou nulo.</summary>
    Task<TSavedCard?> GetSavedCardAsync(long companyId);

    /// <summary>
    /// Grava o cartão salvo da empresa: insere ou substitui o existente (um por empresa). Corrida com outra inserção →
    /// relê e substitui.
    /// </summary>
    Task<TSavedCard> UpsertSavedCardAsync(TSavedCard savedCard);

    /// <summary>Apaga o cartão salvo da empresa (o token não fica). <c>true</c> se havia cartão.</summary>
    Task<bool> DeleteSavedCardAsync(long companyId);

    // ---------- Conciliação (008, R-05) ----------

    /// <summary>
    /// Registra o início da rotina diária de <paramref name="runDate"/>. Já registrada (índice único parcial) →
    /// <c>null</c> (a diária roda uma vez por dia, mesmo após reinício).
    /// </summary>
    Task<TReconciliationRun?> TryStartDailyRunAsync(DateOnly runDate, DateTime startedAt);

    /// <summary>Insere uma rodada (frequente) ou grava os contadores/fim de uma rodada existente.</summary>
    Task<TReconciliationRun> SaveReconciliationRunAsync(TReconciliationRun run);

    /// <summary>Apaga as rodadas frequentes iniciadas antes de <paramref name="startedBefore"/> (retenção de 30 dias).</summary>
    Task<int> DeleteFrequentRunsBeforeAsync(DateTime startedBefore);

    // ---------- Bloqueio ----------

    /// <summary>Empresa bloqueada por falta de pagamento (<c>blocked_at</c> não nulo) — uma consulta indexada (R-06).</summary>
    Task<bool> IsCompanyBlockedAsync(long companyId);
}
