namespace Pontua.Infra.Interfaces.Repository;

public interface IPositionRepository<TModel> where TModel : class
{
    /// <summary>Cargo da empresa; nulo se não existir ou for de outra empresa.</summary>
    Task<TModel?> GetByIdAsync(long companyId, long positionId);

    /// <summary>Todos os cargos da empresa (ativos e arquivados), por nome.</summary>
    Task<List<TModel>> ListByCompanyAsync(long companyId);
    Task<bool> ExistsNameAsync(long companyId, string name, long? exceptPositionId = null);

    /// <summary>Cargo da empresa com o nome (sem diferenciar maiúsculas), ativo ou arquivado; nulo se não houver.</summary>
    Task<TModel?> GetByNameAsync(long companyId, string name);

    /// <summary>
    /// Indica se algum membro (ativo ou desativado) já esteve no cargo em qualquer data (<c>member_positions</c>):
    /// nesse caso o cargo não pode ser excluído, só arquivado (004 › R-12).
    /// </summary>
    Task<bool> HasMemberHistoryAsync(long positionId);

    /// <summary>
    /// Dentre <paramref name="positionIds"/>, os cargos com algum <c>member_positions</c> (uma consulta só, para a
    /// listagem — <c>PositionInfo.hasMemberHistory</c>).
    /// </summary>
    Task<HashSet<long>> ListWithMemberHistoryAsync(IEnumerable<long> positionIds);

    Task<TModel> InsertAsync(TModel position);
    Task<TModel> UpdateAsync(TModel position);

    /// <summary>
    /// Exclusão física do cargo, das versões de jornada e dos convites dele (qualquer status) — só para cargos que nunca
    /// tiveram colaborador (004 › R-12). Participa da transação corrente.
    /// </summary>
    Task DeleteAsync(long positionId);
}
