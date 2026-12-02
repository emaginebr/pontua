using Pontua.DTO.Teams;

namespace Pontua.Domain.Interfaces;

/// <summary>
/// Visão de equipes da tela principal (feature 003, US4: FR-021 a FR-023; research R-08). Tudo calculado para hoje,
/// no fuso da empresa, com consultas em lote.
/// </summary>
public interface ITeamOverviewService
{
    /// <summary>
    /// Resumo por equipe (🧭): responsável → todas, mais o grupo "Sem equipe" (<c>teamId</c> nulo, por último) se
    /// houver membro ativo sem equipe; gerente → as que gerencia; demais → 403. Equipes por nome. Um colaborador em
    /// duas equipes conta nas duas.
    /// </summary>
    Task<List<TeamOverview>> GetOverviewAsync(long companyId, long userId);

    /// <summary>Situação de hoje dos colaboradores ativos da equipe (🛡), por nome.</summary>
    Task<List<CollaboratorStatus>> GetCollaboratorsAsync(long companyId, long userId, long teamId);

    /// <summary>Situação de hoje dos membros ativos sem equipe (👑), por nome.</summary>
    Task<List<CollaboratorStatus>> GetUnassignedAsync(long companyId, long userId);
}
