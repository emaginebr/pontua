using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Pontua.Application.RateLimiting;
using Pontua.API.Extensions;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.DTO;
using Pontua.DTO.Auth;

namespace Pontua.API.Controllers;

/// <summary>
/// Cadastro, entrada (e-mail+senha e Google), dados da própria conta e, na 007, validação do email por código,
/// recuperação de senha e conclusão do assistente de cadastro. Todas as rotas <c>api/auth/*</c> ficam liberadas para
/// contas com email ainda não validado (<c>EmailVerificationFilter</c>).
/// </summary>
[ApiController]
[Route("api/auth")]
[Authorize]
[Produces("application/json")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly IEmailVerificationService _emailVerificationService;
    private readonly IPasswordResetService _passwordResetService;
    private readonly IOnboardingService _onboardingService;

    public AuthController(
        IAuthService authService,
        IEmailVerificationService emailVerificationService,
        IPasswordResetService passwordResetService,
        IOnboardingService onboardingService)
    {
        _authService = authService;
        _emailVerificationService = emailVerificationService;
        _passwordResetService = passwordResetService;
        _onboardingService = onboardingService;
    }

    /// <summary>
    /// Cria a conta por e-mail e senha (senha com no mínimo 8 caracteres e <c>passwordConfirmation</c> igual). Sem convite
    /// (ou convite para outro email), a conta exige validar o email: o código já é enviado e o token devolvido só acessa
    /// <c>api/auth/*</c> até a validação.
    /// </summary>
    /// <response code="201">Conta criada; já devolve o token (<c>user.verificationEmailSent=false</c> se o código não pôde ser enviado).</response>
    /// <response code="400">Dados inválidos (inclusive confirmação diferente da senha).</response>
    /// <response code="409">E-mail já em uso (<c>email_in_use</c>).</response>
    /// <response code="429">Muitas tentativas deste IP (<c>rate_limited</c>, <c>retryAfterSeconds</c>).</response>
    [HttpPost("register")]
    [EnableRateLimiting(RateLimitPolicies.AUTH_ANON)]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResult), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register([FromBody] RegisterInfo info)
    {
        try
        {
            var result = await _authService.RegisterAsync(info);
            return StatusCode(StatusCodes.Status201Created, result);
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Entra com e-mail e senha.</summary>
    /// <response code="200">Token emitido.</response>
    /// <response code="401">"E-mail ou senha inválidos." (também para conta que só usa Google).</response>
    [HttpPost("login")]
    [EnableRateLimiting(RateLimitPolicies.AUTH_ANON)]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login([FromBody] LoginInfo info)
    {
        try
        {
            return Ok(await _authService.LoginAsync(info));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Entra com a conta Google (ID token); cria a conta ou vincula a uma existente com o mesmo e-mail.</summary>
    /// <response code="200">Token emitido (<c>isNewUser</c> quando a conta foi criada agora).</response>
    /// <response code="401">Token do Google inválido.</response>
    /// <response code="404">"Login com Google não está habilitado neste ambiente." (<c>Google:ClientId</c> não configurado).</response>
    [HttpPost("google")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Google([FromBody] GoogleLoginInfo info)
    {
        try
        {
            return Ok(await _authService.GoogleLoginAsync(info));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Dados da conta autenticada.</summary>
    [HttpGet("me")]
    [ProducesResponseType(typeof(UserInfo), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMe()
    {
        try
        {
            return Ok(await _authService.GetMeAsync(User.GetUserId()));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Atualiza o nome da conta autenticada.</summary>
    [HttpPut("me")]
    [ProducesResponseType(typeof(UserInfo), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> UpdateMe([FromBody] UserUpdateInfo info)
    {
        try
        {
            return Ok(await _authService.UpdateMeAsync(User.GetUserId(), info));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>
    /// Troca a senha (<c>currentPassword</c> obrigatório se a conta já tiver senha) ou define a primeira. Encerra as
    /// outras sessões e devolve token novo para esta continuar (007).
    /// </summary>
    /// <response code="200">Senha alterada; token novo.</response>
    /// <response code="400">Nova senha inválida, senha atual ausente ou incorreta.</response>
    [HttpPut("me/password")]
    [ProducesResponseType(typeof(AuthResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ChangePassword([FromBody] PasswordUpdateInfo info)
    {
        try
        {
            return Ok(await _authService.ChangePasswordAsync(User.GetUserId(), info));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    // ---------- 007: validação do email por código ----------

    /// <summary>Envia um código novo de 6 dígitos (o anterior deixa de valer).</summary>
    /// <response code="202">Enviado (<c>resendAvailableInSeconds</c>, <c>sentTo</c> mascarado).</response>
    /// <response code="409">Email já validado (<c>email_already_verified</c>).</response>
    /// <response code="429"><c>verification_resend_too_soon</c> ou <c>verification_hourly_limit</c>, com <c>retryAfterSeconds</c>.</response>
    /// <response code="503">Provedor de email indisponível (<c>email_unavailable</c>).</response>
    [HttpPost("email-verification/send")]
    [EnableRateLimiting(RateLimitPolicies.AUTH_VERIFY)]
    [ProducesResponseType(typeof(EmailVerificationSentInfo), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> SendVerificationCode()
    {
        try
        {
            return StatusCode(StatusCodes.Status202Accepted, await _emailVerificationService.SendCodeAsync(User.GetUserId()));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Confere o código e valida o email; devolve token novo, sem a restrição.</summary>
    /// <response code="200">Email validado.</response>
    /// <response code="400"><c>verification_code_invalid</c> (com <c>attemptsLeft</c>), <c>verification_code_expired</c> ou <c>verification_code_locked</c>.</response>
    /// <response code="409">Email já validado (<c>email_already_verified</c>).</response>
    [HttpPost("email-verification/confirm")]
    [EnableRateLimiting(RateLimitPolicies.AUTH_VERIFY)]
    [ProducesResponseType(typeof(AuthResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ConfirmVerificationCode([FromBody] EmailVerificationConfirmInfo info)
    {
        try
        {
            return Ok(await _authService.ConfirmEmailAsync(User.GetUserId(), info));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Corrige o email ainda não validado e envia código ao novo endereço.</summary>
    /// <response code="202">Código enviado ao novo email.</response>
    /// <response code="409"><c>email_in_use</c> ou <c>email_already_verified</c>.</response>
    /// <response code="429"><c>verification_resend_too_soon</c> ou <c>verification_hourly_limit</c>.</response>
    /// <response code="503">Provedor de email indisponível (<c>email_unavailable</c>).</response>
    [HttpPut("email-verification/email")]
    [EnableRateLimiting(RateLimitPolicies.AUTH_VERIFY)]
    [ProducesResponseType(typeof(EmailVerificationSentInfo), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> ChangeVerificationEmail([FromBody] EmailChangeInfo info)
    {
        try
        {
            return StatusCode(StatusCodes.Status202Accepted,
                await _emailVerificationService.ChangeEmailAsync(User.GetUserId(), info));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    // ---------- 007: assistente de cadastro ----------

    /// <summary>Conclui o assistente de cadastro (idempotente).</summary>
    /// <response code="204">Concluído.</response>
    /// <response code="403">Email ainda não validado (<c>email_not_verified</c>).</response>
    [HttpPost("onboarding/complete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> CompleteOnboarding()
    {
        try
        {
            await _onboardingService.CompleteAsync(User.GetUserId());
            return NoContent();
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    // ---------- 007: recuperação de senha (anônimo) ----------

    /// <summary>
    /// Pede o link de redefinição. Responde sempre 202, exista ou não a conta (inclusive acima do limite de 5 pedidos por
    /// hora); conta só Google recebe email orientando a entrar com o Google.
    /// </summary>
    /// <response code="202">Pedido recebido.</response>
    /// <response code="400">Email mal formado.</response>
    /// <response code="429">Muitas tentativas deste IP (<c>rate_limited</c>).</response>
    [HttpPost("password/forgot")]
    [EnableRateLimiting(RateLimitPolicies.AUTH_ANON)]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ForgotPassword([FromBody] PasswordForgotInfo info)
    {
        try
        {
            await _passwordResetService.ForgotAsync(info);
            return StatusCode(StatusCodes.Status202Accepted);
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Define a nova senha pelo token do link (uso único, 1 h) e encerra as sessões abertas.</summary>
    /// <response code="204">Senha redefinida; entrar de novo com a senha nova.</response>
    /// <response code="400"><c>password_reset_invalid</c> (expirado, usado, substituído ou inexistente) ou dados inválidos.</response>
    /// <response code="429">Muitas tentativas deste IP (<c>rate_limited</c>).</response>
    [HttpPost("password/reset")]
    [EnableRateLimiting(RateLimitPolicies.AUTH_ANON)]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResetPassword([FromBody] PasswordResetInfo info)
    {
        try
        {
            await _passwordResetService.ResetAsync(info);
            return NoContent();
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }
}
