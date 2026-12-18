namespace Pontua.Infra.Interfaces.Repository;

/// <summary>
/// Justificativas de dia (<c>day_justifications</c>, 012). Ativas = aguardando ou aprovadas (no máximo uma por membro
/// e dia, garantido pelo índice único parcial); recusadas e canceladas ficam no histórico.
/// </summary>
public interface IDayJustificationRepository<TJustification>
    where TJustification : class
{
    /// <summary>Justificativa da empresa (rastreada, para transição); nula se não existir ou for de outra empresa.</summary>
    Task<TJustification?> GetByIdAsync(long companyId, long justificationId);

    /// <summary>
    /// Ativas (aguardando ou aprovadas) da empresa com <c>work_date</c> em <c>[start, end]</c>, opcionalmente só dos
    /// membros informados — uma consulta, para os chamadores do avaliador de dia (R-02).
    /// </summary>
    Task<List<TJustification>> ListActiveAsync(long companyId, DateOnly start, DateOnly end, IEnumerable<long>? memberIds = null);

    /// <summary>Última recusada de cada membro e dia em <c>[start, end]</c> (para exibir "Recusado" no dia).</summary>
    Task<List<TJustification>> ListLatestRejectedAsync(long companyId, DateOnly start, DateOnly end, IEnumerable<long>? memberIds = null);

    /// <summary>
    /// Grava uma nova justificativa. Violação do índice único parcial (já há ativa no dia, inclusive concorrente) →
    /// <see cref="UniqueConstraintViolationException"/>.
    /// </summary>
    Task<TJustification> InsertAsync(TJustification justification);

    /// <summary>
    /// Persiste a transição de status condicionada ao status lido (concorrência otimista): <c>false</c> se outra
    /// operação mudou a justificativa antes.
    /// </summary>
    Task<bool> UpdateAsync(TJustification justification);
}
