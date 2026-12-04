using Pontua.DTO.Auth;

namespace Pontua.Domain.Interfaces;

/// <summary>Recuperação de senha por link (007, R-06, FR-017 a FR-020).</summary>
public interface IPasswordResetService
{
    /// <summary>
    /// Sempre termina sem erro para email bem formado (a API responde 202 exista ou não a conta, inclusive acima do
    /// limite de 5 pedidos por hora). Conta com senha → link de 1 h; conta só Google → email orientando a entrar com Google.
    /// </summary>
    Task ForgotAsync(PasswordForgotInfo info);

    /// <summary>Nova senha pelo token do link; encerra as outras sessões. Token inválido → 400 <c>password_reset_invalid</c>.</summary>
    Task ResetAsync(PasswordResetInfo info);
}
