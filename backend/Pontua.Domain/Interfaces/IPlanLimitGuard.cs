using Pontua.Domain.Models;

namespace Pontua.Domain.Interfaces;

/// <summary>
/// Checagem dos limites do plano (data-model.md › Regras de checagem). Sempre dentro da transação do serviço chamador:
/// trava a assinatura (<c>FOR UPDATE</c>, R-04), aplica a virada de período e conta o uso. Recusa com
/// <see cref="Exceptions.PlanLimitException"/> (422 com <c>codigo</c>).
/// </summary>
public interface IPlanLimitGuard
{
    /// <summary>Criar equipe: recusa quando <c>equipes ≥ maxTeams</c> (<c>plan_limit_teams</c>).</summary>
    Task EnsureCanAddTeamAsync(long companyId);

    /// <summary>
    /// Gerar convite com <paramref name="seats"/> vagas ou reativar membro (1 vaga): recusa quando
    /// <c>membros + vagas reservadas + seats &gt; maxMembers</c> (<c>plan_limit_members</c>).
    /// </summary>
    Task EnsureCanAddMembersAsync(long companyId, int seats);

    /// <summary>
    /// Criar ou desarquivar cargo: recusa quando <c>cargos não arquivados ≥ maxPositions</c>
    /// (<c>plan_limit_positions</c>, R-13).
    /// </summary>
    Task EnsureCanAddPositionAsync(long companyId);

    /// <summary>
    /// Aceitar convite: recusa convite esgotado (relido sob a trava; 422 sem código) e, descontando as vagas do próprio
    /// convite, <c>membros + outras vagas reservadas + 1 &gt; maxMembers</c> (<c>plan_limit_members</c>, mensagem do
    /// convidado).
    /// </summary>
    Task EnsureCanAcceptAsync(long companyId, Invitation invitation);
}
