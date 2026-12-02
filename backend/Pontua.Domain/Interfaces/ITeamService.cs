using Pontua.DTO.Teams;

namespace Pontua.Domain.Interfaces;

/// <summary>
/// Equipes, colaboradores e gerentes (feature 003, US2/US3: FR-005 a FR-010, FR-013, FR-017). Permissões:
/// 👑 só o responsável; 🛡 o responsável ou um gerente ativo da equipe da rota.
/// </summary>
public interface ITeamService
{
    /// <summary>Equipes por nome: responsável → todas; gerente → as que gerencia; demais → 403.</summary>
    Task<List<TeamInfo>> ListAsync(long companyId, long userId);

    /// <summary>Detalhe com gerentes e colaboradores (🛡). Equipe inexistente ou excluída → 404.</summary>
    Task<TeamDetail> GetAsync(long companyId, long userId, long teamId);

    /// <summary>Cria a equipe (👑). Nome já usado por equipe não excluída (sem diferenciar maiúsculas) → 409.</summary>
    Task<TeamInfo> CreateAsync(long companyId, long userId, TeamInsertInfo info);

    /// <summary>Renomeia a equipe (👑). Nome já usado por outra equipe → 409.</summary>
    Task<TeamInfo> RenameAsync(long companyId, long userId, long teamId, TeamUpdateInfo info);

    /// <summary>
    /// Exclusão lógica (👑), numa transação: <c>deleted_at</c>, encerra os vínculos de colaborador e de gerente e
    /// revoga os convites ativos da equipe (FR-009). O nome volta a ficar disponível.
    /// </summary>
    Task DeleteAsync(long companyId, long userId, long teamId);

    /// <summary>
    /// Inclui colaboradores (🛡, 1–50). Membro inexistente → 404; inativo → 422; quem já é colaborador é ignorado.
    /// Devolve o detalhe atualizado.
    /// </summary>
    Task<TeamDetail> AddMembersAsync(long companyId, long userId, long teamId, TeamMembersAddInfo info);

    /// <summary>Remove o colaborador só desta equipe (🛡). Sem vínculo ativo → sem efeito; membro inexistente → 404.</summary>
    Task RemoveMemberAsync(long companyId, long userId, long teamId, long memberId);

    /// <summary>
    /// Designa um gerente (👑); não exige ser colaborador. Membro inexistente → 404; inativo → 422; já gerente → 409.
    /// </summary>
    Task<TeamDetail> AddManagerAsync(long companyId, long userId, long teamId, TeamManagerAddInfo info);

    /// <summary>Remove a gerência (👑). Sem gerência ativa → sem efeito; membro inexistente → 404.</summary>
    Task RemoveManagerAsync(long companyId, long userId, long teamId, long memberId);

    /// <summary>
    /// Membros ativos da empresa que não são colaboradores desta equipe (🛡), por nome, filtrados por
    /// <paramref name="search"/> (contém, sem diferenciar maiúsculas), no máximo 50.
    /// </summary>
    Task<List<MemberPick>> ListCandidatesAsync(long companyId, long userId, long teamId, string? search);
}
