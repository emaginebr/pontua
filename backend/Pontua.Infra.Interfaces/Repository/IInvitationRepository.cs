namespace Pontua.Infra.Interfaces.Repository;

public interface IInvitationRepository<TModel> where TModel : class
{
    Task<TModel?> GetByIdAsync(long companyId, long invitationId);
    Task<TModel?> GetByTokenAsync(string token);

    /// <summary>Convites da empresa com <c>created_at</c> em [<paramref name="fromUtc"/>, <paramref name="toUtc"/>).</summary>
    Task<List<TModel>> ListByCompanyAsync(long companyId, DateTime fromUtc, DateTime toUtc);

    Task<TModel> InsertAsync(TModel invitation);
    Task<TModel> UpdateAsync(TModel invitation);

    /// <summary>
    /// Incrementa <c>accepted_count</c> de forma atômica no banco (<c>accepted_count = accepted_count + 1</c>), sem
    /// leitura-incremento-gravação: aceites concorrentes não perdem contagem. Participa da transação corrente.
    /// </summary>
    Task IncrementAcceptedCountAsync(long invitationId);

    /// <summary>
    /// <c>accepted_count</c> atual lido do banco (sem cache do contexto). Usado no aceite depois da trava da assinatura
    /// (004, R-04) para ver os aceites já confirmados por transações concorrentes.
    /// </summary>
    Task<int> GetAcceptedCountAsync(long invitationId);

    /// <summary>
    /// Revoga (<c>revoked_at = agora</c>) os convites ativos (não revogados e não expirados) da equipe, em um único
    /// <c>UPDATE</c> que participa da transação corrente (exclusão de equipe, FR-009). Devolve quantos foram revogados.
    /// </summary>
    Task<int> RevokeActiveByTeamAsync(long teamId, DateTime utcNow);

    /// <summary>
    /// Revoga os convites ativos (não revogados, não expirados e não esgotados) do cargo em um único <c>UPDATE</c> na
    /// transação corrente (arquivar cargo, 004 › R-11). Devolve quantos foram revogados.
    /// </summary>
    Task<int> RevokeActiveByPositionAsync(long positionId, DateTime utcNow);
}
