using Pontua.DTO.Members;
using Pontua.DTO.Schedules;

namespace Pontua.Domain.Interfaces;

/// <summary>Membros da empresa (FR-015, FR-022d).</summary>
public interface IMemberService
{
    /// <summary>
    /// Membros por nome (responsável: todos; gerente: só os colaboradores das equipes que gerencia; demais → 403).
    /// <paramref name="status"/>: <c>active</c> (padrão), <c>inactive</c> ou <c>all</c>; <paramref name="positionId"/>
    /// filtra pelo cargo vigente hoje; <paramref name="teamId"/> filtra pelos colaboradores atuais da equipe (gerente
    /// só com equipe que gerencia → senão 403; equipe inexistente → 404).
    /// </summary>
    Task<List<MemberInfo>> ListAsync(long companyId, long userId, string? status, long? positionId, long? teamId = null);

    /// <summary>O membro chamador, com cargo e jornada vigentes hoje.</summary>
    Task<MemberInfo> GetMeAsync(long companyId, long userId);

    /// <summary>Detalhe com <c>positionHistory</c> e <c>scheduleHistory</c> (o próprio, o responsável ou o gerente de uma equipe do membro).</summary>
    Task<MemberInfo> GetAsync(long companyId, long userId, long memberId);

    /// <summary>
    /// Novo cargo a partir de <c>effectiveFrom</c> (padrão hoje; passada → 422), com autoria. O responsável, ou o
    /// gerente de uma equipe de que o alvo é colaborador (FR-014): 403 se o alvo for ele mesmo, o responsável ou outro
    /// gerente de uma equipe que ele gerencia.
    /// </summary>
    Task<MemberInfo> ChangePositionAsync(long companyId, long userId, long memberId, MemberPositionUpdateInfo info);

    /// <summary>
    /// Nova versão de jornada própria do membro (FR-011; vigência passada → 422; cargo sem ponto na vigência → 422).
    /// Só o responsável.
    /// </summary>
    Task<ScheduleInfo> SetOwnScheduleAsync(long companyId, long userId, long memberId, ScheduleInput input);

    /// <summary>
    /// Volta à jornada do cargo a partir de <paramref name="effectiveFrom"/> (padrão hoje; passada → 422): descarta
    /// versões próprias dessa data em diante e grava uma versão <c>inherits_position</c>. Só o responsável.
    /// </summary>
    Task ClearOwnScheduleAsync(long companyId, long userId, long memberId, DateOnly? effectiveFrom);

    /// <summary>Desativa (o responsável → 422); encerra os vínculos de equipe e de gerência (FR-010).</summary>
    Task DeactivateAsync(long companyId, long userId, long memberId);

    /// <summary>Reativa com <c>active_since</c> = hoje, mantendo o último cargo. Só o responsável.</summary>
    Task ReactivateAsync(long companyId, long userId, long memberId);
}
