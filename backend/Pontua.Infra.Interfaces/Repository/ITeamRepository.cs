namespace Pontua.Infra.Interfaces.Repository;

/// <summary>
/// Equipes (<c>teams</c>), colaboradores (<c>team_members</c>) e gerentes (<c>team_managers</c>) — R-04 da 003.
/// Equipes excluídas e vínculos removidos (lógicos) nunca são devolvidos, exceto quando indicado.
/// </summary>
public interface ITeamRepository<TTeam, TTeamMember, TTeamManager>
    where TTeam : class
    where TTeamMember : class
    where TTeamManager : class
{
    /// <summary>Equipe não excluída da empresa; nula se não existir, for de outra empresa ou estiver excluída.</summary>
    Task<TTeam?> GetByIdAsync(long companyId, long teamId);

    /// <summary>Equipes não excluídas da empresa, por nome.</summary>
    Task<List<TTeam>> ListByCompanyAsync(long companyId);

    /// <summary>Equipes não excluídas com os ids informados, por nome.</summary>
    Task<List<TTeam>> ListByIdsAsync(IEnumerable<long> teamIds);

    /// <summary>Nome já usado (sem diferenciar maiúsculas) por outra equipe não excluída da empresa.</summary>
    Task<bool> ExistsNameAsync(long companyId, string name, long? exceptTeamId = null);

    /// <summary>Índice único parcial do nome violado → <see cref="UniqueConstraintViolationException"/>.</summary>
    Task<TTeam> InsertAsync(TTeam team);

    Task<TTeam> UpdateAsync(TTeam team);

    /// <summary>Equipes ativas que o membro gerencia (vínculo ativo).</summary>
    Task<List<long>> ListManagedTeamIdsAsync(long memberId);

    /// <summary>Equipes ativas de que o membro é colaborador (vínculo ativo).</summary>
    Task<List<long>> ListTeamIdsAsync(long memberId);

    /// <summary>Vínculos ativos de colaboradores das equipes ativas informadas.</summary>
    Task<List<TTeamMember>> ListActiveCollaboratorsAsync(IEnumerable<long> teamIds);

    /// <summary>Membros ativos da empresa sem vínculo ativo de colaborador em nenhuma equipe ativa.</summary>
    Task<List<long>> ListUnassignedActiveMembersAsync(long companyId);

    /// <summary>O membro é colaborador ativo de alguma das equipes ativas informadas.</summary>
    Task<bool> IsCollaboratorOfAnyAsync(long memberId, IEnumerable<long> teamIds);

    /// <summary>Gerentes ativos da equipe.</summary>
    Task<List<TTeamManager>> ListManagersAsync(long teamId);

    /// <summary>Vínculos ativos de colaborador dos membros informados, com a equipe (só equipes ativas).</summary>
    Task<List<TTeamMember>> ListCollaboratorLinksOfMembersAsync(IEnumerable<long> memberIds);

    /// <summary>
    /// Vínculos de colaborador (ativos e encerrados) dos membros informados que se sobrepõem ao intervalo UTC
    /// <c>[fromUtc, toUtc)</c>, com a equipe — só equipes não excluídas. Base do calendário de feriados (014, R-03).
    /// </summary>
    Task<List<TTeamMember>> ListCollaboratorHistoryOfMembersAsync(IEnumerable<long> memberIds, DateTime fromUtc, DateTime toUtc);

    /// <summary>Gerências ativas dos membros informados, com a equipe (só equipes ativas).</summary>
    Task<List<TTeamManager>> ListManagerLinksOfMembersAsync(IEnumerable<long> memberIds);

    /// <summary>
    /// Insere os vínculos de colaborador. Índice único parcial <c>(team_id, member_id)</c> violado →
    /// <see cref="UniqueConstraintViolationException"/>.
    /// </summary>
    Task AddCollaboratorsAsync(IEnumerable<TTeamMember> links);

    /// <summary>Índice único parcial <c>(team_id, member_id)</c> violado → <see cref="UniqueConstraintViolationException"/>.</summary>
    Task<TTeamManager> AddManagerAsync(TTeamManager link);

    /// <summary>
    /// Membros ativos da empresa da equipe que não são colaboradores ativos dela, filtrados por nome (contém, sem
    /// diferenciar maiúsculas), por nome, no máximo <paramref name="limit"/>.
    /// </summary>
    Task<List<long>> ListCandidatesAsync(long teamId, string? search, int limit = 50);

    /// <summary>Encerra (remoção lógica) todos os vínculos ativos de colaborador e de gerente do membro (FR-010).</summary>
    Task RemoveAllLinksOfMemberAsync(long memberId, long userId, DateTime utcNow);

    /// <summary>Gerentes ativos das equipes informadas.</summary>
    Task<List<TTeamManager>> ListManagersOfTeamsAsync(IEnumerable<long> teamIds);

    /// <summary>Encerra o vínculo ativo de colaborador do membro na equipe. <c>false</c> se não havia vínculo ativo.</summary>
    Task<bool> RemoveCollaboratorAsync(long teamId, long memberId, long userId, DateTime utcNow);

    /// <summary>Encerra a gerência ativa do membro na equipe. <c>false</c> se não havia gerência ativa.</summary>
    Task<bool> RemoveManagerAsync(long teamId, long memberId, long userId, DateTime utcNow);

    /// <summary>Encerra todos os vínculos ativos de colaborador e de gerente da equipe (exclusão, FR-009).</summary>
    Task RemoveAllLinksOfTeamAsync(long teamId, long userId, DateTime utcNow);
}
