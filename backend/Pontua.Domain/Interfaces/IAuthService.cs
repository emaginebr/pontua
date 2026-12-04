using Pontua.DTO.Auth;

namespace Pontua.Domain.Interfaces;

/// <summary>Contas e autenticação (R-02, FR-001).</summary>
public interface IAuthService
{
    /// <summary>
    /// Cria a conta por e-mail e senha; e-mail já usado → 409 <c>email_in_use</c>. 007: exige validação do email (código
    /// enviado; <c>user.verificationEmailSent=false</c> se o provedor falhou), salvo convite ativo com o mesmo email.
    /// </summary>
    Task<AuthResult> RegisterAsync(RegisterInfo info);

    /// <summary>Entrada por e-mail e senha; qualquer falha de credencial → 401 genérico.</summary>
    Task<AuthResult> LoginAsync(LoginInfo info);

    /// <summary>Entrada com a conta Google: cria a conta ou vincula por e-mail; token inválido → 401; sem <c>Google:ClientId</c> → 404 (desabilitado).</summary>
    Task<AuthResult> GoogleLoginAsync(GoogleLoginInfo info);

    Task<UserInfo> GetMeAsync(long userId);
    Task<UserInfo> UpdateMeAsync(long userId, UserUpdateInfo info);

    /// <summary>
    /// Troca a senha (exige a atual se a conta já tiver senha) ou define a primeira senha. 007: incrementa a versão de
    /// sessão (encerra as outras) e devolve token novo para a sessão atual.
    /// </summary>
    Task<AuthResult> ChangePasswordAsync(long userId, PasswordUpdateInfo info);

    /// <summary>Valida o email pelo código (007) e devolve token novo, sem a restrição de email não validado.</summary>
    Task<AuthResult> ConfirmEmailAsync(long userId, EmailVerificationConfirmInfo info);

    /// <summary>
    /// Token novo para a conta no estado atual (007, R-09: depois do aceite de convite que validou o email, sem a
    /// restrição de email não validado). Usuário inexistente → 401.
    /// </summary>
    Task<AuthResult> IssueTokenAsync(long userId);
}
