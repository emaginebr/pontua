using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;

namespace Pontua.Domain.Services;

public static class AccessPolicyExtensions
{
    /// <summary>
    /// Permissão "🧭 ou o próprio": o próprio membro sempre; outro membro exige
    /// <see cref="ICompanyAccessPolicy.RequireCanSuperviseAsync"/> (responsável ou gerente de uma equipe de que o alvo
    /// é colaborador hoje).
    /// </summary>
    public static async Task RequireSelfOrSuperviseAsync(
        this ICompanyAccessPolicy policy,
        AccessContext context,
        long targetMemberId)
    {
        var ownMemberId = context.RequireMember();
        if (ownMemberId == targetMemberId)
            return;
        await policy.RequireCanSuperviseAsync(context, targetMemberId);
    }

    /// <summary>
    /// Permissão de análise (aprovar/recusar marcações e justificativas, FR-009 da 012): o responsável analisa
    /// qualquer membro, inclusive a si; o gerente só os colaboradores atuais das equipes que gerencia, nunca a si
    /// mesmo (403 com <paramref name="ownMessage"/>).
    /// </summary>
    public static async Task RequireCanReviewAsync(
        this ICompanyAccessPolicy policy,
        AccessContext context,
        long targetMemberId,
        string ownMessage)
    {
        if (!context.IsOwner && targetMemberId == context.MemberId)
            throw new ForbiddenException(ownMessage);
        await policy.RequireCanSuperviseAsync(context, targetMemberId);
    }
}
