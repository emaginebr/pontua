namespace Pontua.Infra.Interfaces.Repository;

/// <summary>
/// Assinatura da empresa (1:1), histórico de trocas de plano e contagens de uso (004, R-02/R-04/R-06).
/// </summary>
public interface ISubscriptionRepository<TSubscription, TChange>
    where TSubscription : class
    where TChange : class
{
    /// <summary>
    /// <c>SELECT … FROM company_subscriptions WHERE company_id = @id FOR UPDATE</c>: trava a linha da empresa até o fim
    /// da transação corrente (R-04), serializando checagens de limite e trocas de plano. Exige transação aberta
    /// (<see cref="InvalidOperationException"/> fora dela). Devolve a entidade rastreada (atualize com
    /// <see cref="UpdateAsync"/>), ou nulo se a empresa não tem assinatura.
    /// </summary>
    Task<TSubscription?> GetForUpdateAsync(long companyId);

    /// <summary>Leitura sem trava e sem rastreamento.</summary>
    Task<TSubscription?> GetAsync(long companyId);

    /// <summary>Assinatura ligada à assinatura do provedor (<c>sub_…</c>), sem trava e sem rastreamento (005).</summary>
    Task<TSubscription?> GetByProviderSubscriptionIdAsync(string providerSubscriptionId);

    Task<TSubscription> InsertAsync(TSubscription subscription);

    // ---------- Conciliação (008, R-05/R-07) ----------

    /// <summary>Empresas não bloqueadas com a vigência terminada até <paramref name="utcNow"/> (virada pendente), no máximo <paramref name="take"/>.</summary>
    Task<List<long>> ListCompanyIdsDueForTurnoverAsync(DateTime utcNow, int take);

    /// <summary>Empresas em plano pago com assinatura no provedor ativa (sem cancelamento pendente), no máximo <paramref name="take"/>.</summary>
    Task<List<long>> ListCompanyIdsWithProviderSubscriptionAsync(int take);

    /// <summary>Empresas com cancelamento da assinatura no provedor pendente (<c>provider_cancel_pending_at</c>).</summary>
    Task<List<long>> ListCompanyIdsWithProviderCancelPendingAsync(int take);
    Task<TSubscription> UpdateAsync(TSubscription subscription);

    Task<TChange> InsertChangeAsync(TChange change);

    /// <summary>Histórico da empresa, do mais recente para o mais antigo, no máximo <paramref name="take"/> itens.</summary>
    Task<List<TChange>> ListChangesAsync(long companyId, int take);

    /// <summary>Membros com <c>status = Active</c> (inclui responsável, gerentes e cargos sem ponto).</summary>
    Task<int> CountActiveMembersAsync(long companyId);

    /// <summary>
    /// Soma de <c>max_uses − accepted_count</c> dos convites ativos (não revogados, não expirados em
    /// <paramref name="utcNow"/>, não esgotados), sem o convite <paramref name="excludeInvitationId"/>.
    /// </summary>
    Task<int> SumReservedSeatsAsync(long companyId, DateTime utcNow, long? excludeInvitationId = null);

    /// <summary>Equipes com <c>deleted_at is null</c>.</summary>
    Task<int> CountActiveTeamsAsync(long companyId);

    /// <summary>Cargos com <c>archived_at is null</c> (com ou sem membros, registrando ponto ou não; R-13).</summary>
    Task<int> CountActivePositionsAsync(long companyId);
}
