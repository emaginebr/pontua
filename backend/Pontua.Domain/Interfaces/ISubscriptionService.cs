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

    /// <summary>Resumo do plano para <c>CompanyInfo.plan</c> (aplica a virada de período antes).</summary>
    Task<CompanyPlanSummary> GetSummaryAsync(long companyId);

    /// <summary>Catálogo, assinatura e uso; membro ativo (sem vínculo → 404).</summary>
    Task<PlanOverview> GetOverviewAsync(long companyId, long userId);

    /// <summary>
    /// Troca de plano pelo responsável (403 para os demais): upgrade e mensal → anual valem já com pagamento simulado
    /// (recusado → 422 <c>payment_declined</c>); downgrade e anual → mensal ficam agendados para o fim do período se a
    /// empresa cabe no destino (senão 422 <c>plan_downgrade_blocked</c> com <c>gap</c>); mesmo plano → 400.
    /// </summary>
    Task<PlanChangeResult> ChangeAsync(long companyId, long userId, PlanChangeInsertInfo info);

    /// <summary>Cancela a troca agendada (só o responsável); sem agendamento → sem efeito.</summary>
    Task CancelScheduledAsync(long companyId, long userId);

    /// <summary>Histórico de trocas (só o responsável), mais recentes primeiro, no máximo 50.</summary>
    Task<List<PlanChangeInfo>> ListHistoryAsync(long companyId, long userId);
}
