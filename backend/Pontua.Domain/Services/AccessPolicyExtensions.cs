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
}
