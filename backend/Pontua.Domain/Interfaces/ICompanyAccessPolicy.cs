using Pontua.Domain.Models;

namespace Pontua.Domain.Interfaces;

/// <summary>Política de acesso por empresa (R-03) e por equipe (R-06 da 003).</summary>
public interface ICompanyAccessPolicy
{
    /// <summary>
    /// Resolve o acesso do usuário na empresa (equipes gerenciadas, equipes de que é colaborador e se o cargo vigente
    /// hoje registra ponto). Nunca lança: sem vínculo → <c>IsActive = false</c>.
    /// </summary>
    Task<AccessContext> GetContextAsync(long companyId, long userId);

    /// <summary>Contexto de um membro ativo; sem vínculo ativo → 404.</summary>
    Task<AccessContext> RequireMemberAsync(long companyId, long userId);

    /// <summary>Contexto do responsável; sem vínculo → 404, sem ser responsável → 403.</summary>
    Task<AccessContext> RequireOwnerAsync(long companyId, long userId);

    /// <summary>
    /// Exige poder supervisionar o membro alvo: o responsável sempre; o gerente só se o alvo for colaborador ativo de
    /// alguma equipe que ele gerencia (participação atual, inclusive para consultar dias passados — R-04).
    /// Alvo inexistente na empresa → 404; sem permissão → 403.
    /// </summary>
    Task RequireCanSuperviseAsync(AccessContext context, long targetMemberId);

    /// <summary>Mesma regra de <see cref="RequireCanSuperviseAsync"/>, sem lançar 403.</summary>
    Task<bool> CanSuperviseAsync(AccessContext context, long targetMemberId);

    /// <summary>
    /// Membros que o chamador supervisiona: <c>null</c> para o responsável (todos); para os demais, os colaboradores
    /// ativos das equipes que gerenciam (vazio se não gerenciam nenhuma).
    /// </summary>
    Task<IReadOnlySet<long>?> SupervisedMemberIdsAsync(AccessContext context);

    /// <summary>
    /// Exige ser o responsável ou gerente ativo da equipe. Equipe inexistente, de outra empresa ou excluída → 404;
    /// sem permissão → 403. Devolve a equipe.
    /// </summary>
    Task<Team> RequireManagesTeamAsync(AccessContext context, long teamId);

    /// <summary>
    /// Pode trocar o cargo do alvo (FR-014): o responsável sempre; o gerente só se o alvo for supervisionável, não for
    /// ele mesmo, não for o responsável e não for gerente de nenhuma equipe que o chamador gerencia.
    /// Alvo inexistente na empresa → 404.
    /// </summary>
    Task<bool> CanChangePositionAsync(AccessContext context, long targetMemberId);
}
