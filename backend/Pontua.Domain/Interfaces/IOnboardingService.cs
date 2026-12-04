using Pontua.Domain.Models;
using Pontua.DTO.Auth;

namespace Pontua.Domain.Interfaces;

/// <summary>Assistente de cadastro retomável (007, R-08): passo derivado do servidor e conclusão.</summary>
public interface IOnboardingService
{
    /// <summary>
    /// <c>verify</c> (validação pendente) → <c>done</c> (concluído) → <c>company</c> (sem empresa) → <c>payment</c>
    /// (cobrança de contratação em aberto) → <c>plan</c>.
    /// </summary>
    Task<OnboardingInfo> GetAsync(User user);

    /// <summary>Conclui o assistente (idempotente). Email ainda não validado → 403 <c>email_not_verified</c>.</summary>
    Task CompleteAsync(long userId);
}
