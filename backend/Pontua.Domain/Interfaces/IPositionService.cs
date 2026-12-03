using Pontua.DTO.Positions;
using Pontua.DTO.Schedules;

namespace Pontua.Domain.Interfaces;

/// <summary>Cargos e jornadas versionadas dos cargos (FR-008 a FR-012, R-08).</summary>
public interface IPositionService
{
    /// <summary>
    /// Cargos da empresa com a jornada vigente hoje e o nº de membros ativos (membro ativo). <paramref name="status"/>:
    /// <c>active</c> (padrão), <c>archived</c> ou <c>all</c>; outro valor → 400.
    /// </summary>
    Task<List<PositionInfo>> ListAsync(long companyId, long userId, string? status = null);

    /// <summary>Cargo com o histórico de jornadas (membro ativo); inexistente → 404.</summary>
    Task<PositionInfo> GetAsync(long companyId, long userId, long positionId);

    /// <summary>
    /// Cria o cargo com a jornada vigente a partir de hoje (responsável); nome repetido (também de cargo arquivado) → 409;
    /// sem vaga no limite de cargos do plano → 422 <c>plan_limit_positions</c>.
    /// </summary>
    Task<PositionInfo> CreateAsync(long companyId, long userId, PositionInsertInfo info);

    /// <summary>Renomeia o cargo (responsável); nome repetido → 409; cargo arquivado → 422.</summary>
    Task<PositionInfo> UpdateAsync(long companyId, long userId, long positionId, PositionUpdateInfo info);

    /// <summary>
    /// Grava nova versão da jornada (responsável). Vigência no passado → 422; na mesma data de uma versão
    /// existente (hoje ou futura) → substitui; cargo arquivado → 422.
    /// </summary>
    Task<ScheduleInfo> SaveScheduleAsync(long companyId, long userId, long positionId, ScheduleInput input);

    /// <summary>
    /// Exclui cargo que nunca teve colaborador (responsável), com os convites (qualquer status) e as jornadas dele; com
    /// membros ativos → 422; com histórico de membros (<c>member_positions</c>) → 409 sugerindo arquivar.
    /// </summary>
    Task DeleteAsync(long companyId, long userId, long positionId);

    /// <summary>
    /// Arquiva o cargo (responsável): sai do limite e das escolhas de cargo e revoga os convites ativos dele. Membro
    /// ativo no cargo hoje ou com vínculo futuro → 422. Já arquivado → sem efeito.
    /// </summary>
    Task ArchiveAsync(long companyId, long userId, long positionId);

    /// <summary>
    /// Desarquiva o cargo (responsável); sem vaga no limite de cargos → 422 <c>plan_limit_positions</c>. Já ativo → sem
    /// efeito.
    /// </summary>
    Task UnarchiveAsync(long companyId, long userId, long positionId);
}
