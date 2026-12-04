using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Validators;
using Pontua.DTO.Auth;
using Pontua.DTO.Settings;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>
/// Cadastro, entrada (e-mail+senha e Google) e dados da própria conta (R-02). O e-mail é sempre gravado e
/// comparado em minúsculas; falhas de login devolvem a mesma mensagem genérica, sem revelar se o e-mail existe.
/// 007: cadastro por email/senha exige validação do email por código (R-05) e abre o assistente de cadastro (R-08);
/// conta Google nova já nasce validada; contas anteriores não são obrigadas a validar. Troca de senha encerra as outras
/// sessões (<c>session_version</c>, R-06).
/// </summary>
public class AuthService : IAuthService
{
    public const string INVALID_CREDENTIALS_MESSAGE = "E-mail ou senha inválidos.";
    public const string INVALID_GOOGLE_TOKEN_MESSAGE = "Token do Google inválido.";
    public const string EMAIL_IN_USE_MESSAGE = "Este e-mail já está em uso.";
    public const string GOOGLE_LOGIN_DISABLED_MESSAGE = "Login com Google não está habilitado neste ambiente.";

    private readonly IUserRepository<User> _userRepository;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly ITokenService _tokenService;
    private readonly IGoogleTokenAppService _googleTokenAppService;
    private readonly GoogleSettings _googleSettings;
    private readonly IClock _clock;
    private readonly IValidator<RegisterInfo> _registerValidator;
    private readonly IValidator<LoginInfo> _loginValidator;
    private readonly IValidator<GoogleLoginInfo> _googleLoginValidator;
    private readonly IValidator<UserUpdateInfo> _userUpdateValidator;
    private readonly IValidator<PasswordUpdateInfo> _passwordUpdateValidator;
    private readonly IEmailVerificationService _emailVerificationService;
    private readonly IOnboardingService _onboardingService;
    private readonly IInvitationRepository<Invitation> _invitationRepository;
    private readonly ISessionVersionStore _sessionVersionStore;
    private readonly IEmailOutbox _emailOutbox;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        IUserRepository<User> userRepository,
        IPasswordHasher<User> passwordHasher,
        ITokenService tokenService,
        IGoogleTokenAppService googleTokenAppService,
        IOptions<GoogleSettings> googleSettings,
        IClock clock,
        IValidator<RegisterInfo> registerValidator,
        IValidator<LoginInfo> loginValidator,
        IValidator<GoogleLoginInfo> googleLoginValidator,
        IValidator<UserUpdateInfo> userUpdateValidator,
        IValidator<PasswordUpdateInfo> passwordUpdateValidator,
        IEmailVerificationService emailVerificationService,
        IOnboardingService onboardingService,
        IInvitationRepository<Invitation> invitationRepository,
        ISessionVersionStore sessionVersionStore,
        IEmailOutbox emailOutbox,
        ILogger<AuthService> logger)
    {
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _tokenService = tokenService;
        _googleTokenAppService = googleTokenAppService;
        _googleSettings = googleSettings.Value;
        _clock = clock;
        _registerValidator = registerValidator;
        _loginValidator = loginValidator;
        _googleLoginValidator = googleLoginValidator;
        _userUpdateValidator = userUpdateValidator;
        _passwordUpdateValidator = passwordUpdateValidator;
        _emailVerificationService = emailVerificationService;
        _onboardingService = onboardingService;
        _invitationRepository = invitationRepository;
        _sessionVersionStore = sessionVersionStore;
        _emailOutbox = emailOutbox;
        _logger = logger;
    }

    public async Task<AuthResult> RegisterAsync(RegisterInfo info)
    {
        await _registerValidator.EnsureValidAsync(info);

        var email = User.NormalizeEmail(info.Email);
        if (await _userRepository.ExistsEmailAsync(email))
            throw EmailInUse();

        var now = _clock.UtcNow;
        var user = new User
        {
            Name = info.Name.Trim(),
            Email = email,
            CreatedAt = now,
            UpdatedAt = now
        };

        // 007 (R-09): convite ativo → sem assistente de empresa; com o mesmo email do convite o email já conta como
        // validado (recebeu o convite naquela caixa). Sem convite, convite inválido ou outro email → exige o código.
        var invitation = await FindActiveInvitationAsync(info.InvitationToken, now);
        if (invitation != null)
            user.OnboardingCompletedAt = now;
        if (invitation?.InviteeEmail != null && User.NormalizeEmail(invitation.InviteeEmail) == email)
            user.EmailVerifiedAt = now;
        else
            user.EmailVerificationRequired = true;

        user.PasswordHash = _passwordHasher.HashPassword(user, info.Password);
        user = await _userRepository.InsertAsync(user);
        _logger.LogInformation("Conta criada por e-mail: usuário {UserId} (convite: {ByInvitation}, validação exigida: {Required}).",
            user.UserId, invitation != null, user.EmailVerificationRequired);

        bool? verificationEmailSent = null;
        if (user.IsEmailVerificationPending)
            verificationEmailSent = await _emailVerificationService.SendInitialCodeAsync(user);
        else
            user = await SendWelcomeAsync(user, now); // convite com o mesmo email: já nasce validada (T027)

        var result = await BuildResultAsync(user, isNewUser: true);
        result.User.VerificationEmailSent = verificationEmailSent;
        return result;
    }

    public async Task<AuthResult> LoginAsync(LoginInfo info)
    {
        await _loginValidator.EnsureValidAsync(info);

        var user = await _userRepository.GetByEmailAsync(User.NormalizeEmail(info.Email));
        // Conta inexistente ou só-Google: mesma resposta de senha errada.
        if (user == null || !user.HasPassword)
            throw new UnauthorizedException(INVALID_CREDENTIALS_MESSAGE);

        var verification = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash!, info.Password);
        if (verification == PasswordVerificationResult.Failed)
            throw new UnauthorizedException(INVALID_CREDENTIALS_MESSAGE);

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = _passwordHasher.HashPassword(user, info.Password);
            user.UpdatedAt = _clock.UtcNow;
            await _userRepository.UpdateAsync(user);
        }

        return await BuildResultAsync(user, isNewUser: false);
    }

    public async Task<AuthResult> GoogleLoginAsync(GoogleLoginInfo info)
    {
        // Login com Google é opcional: sem Google:ClientId o recurso não existe neste ambiente (404), sem chamar o Google.
        if (!_googleSettings.IsEnabled)
        {
            _logger.LogInformation("POST /api/auth/google recusado: Google:ClientId não configurado (login com Google desabilitado).");
            throw new NotFoundException(GOOGLE_LOGIN_DISABLED_MESSAGE);
        }

        await _googleLoginValidator.EnsureValidAsync(info);

        var google = await _googleTokenAppService.ValidateAsync(info.IdToken)
            ?? throw new UnauthorizedException(INVALID_GOOGLE_TOKEN_MESSAGE);

        var user = await _userRepository.GetByGoogleSubjectAsync(google.Subject);
        if (user != null)
            return await BuildResultAsync(user, isNewUser: false);

        var email = User.NormalizeEmail(google.Email);
        var now = _clock.UtcNow;

        user = await _userRepository.GetByEmailAsync(email);
        if (user != null)
        {
            // Vincula a conta Google à conta existente com o mesmo e-mail (R-02; o Google garante e-mail verificado).
            if (user.HasGoogle)
                throw new ConflictException("Este e-mail já está vinculado a outra conta Google.");
            user.GoogleSubject = google.Subject;
            // 007: o Google garante a posse do email — conta com validação pendente passa a validada (e recebe as
            // boas-vindas, uma única vez; T027).
            var verificationWasPending = user.IsEmailVerificationPending;
            user.EmailVerifiedAt ??= now;
            user.UpdatedAt = now;
            if (verificationWasPending)
                await AccountEmails.EnqueueWelcomeAsync(_emailOutbox, user, now);
            user = await _userRepository.UpdateAsync(user);
            _logger.LogInformation("Conta Google vinculada ao usuário {UserId}.", user.UserId);
            return await BuildResultAsync(user, isNewUser: false);
        }

        user = new User
        {
            Name = DisplayName(google.Name, email),
            Email = email,
            GoogleSubject = google.Subject,
            // 007 (FR-016): email verificado pelo Google; segue o assistente a partir do passo Empresa.
            EmailVerifiedAt = now,
            CreatedAt = now,
            UpdatedAt = now
        };
        user = await _userRepository.InsertAsync(user);
        _logger.LogInformation("Conta criada pelo Google: usuário {UserId}.", user.UserId);
        user = await SendWelcomeAsync(user, now);
        return await BuildResultAsync(user, isNewUser: true);
    }

    public async Task<UserInfo> GetMeAsync(long userId) => await ToInfoAsync(await RequireUserAsync(userId));

    public async Task<UserInfo> UpdateMeAsync(long userId, UserUpdateInfo info)
    {
        await _userUpdateValidator.EnsureValidAsync(info);

        var user = await RequireUserAsync(userId);
        user.Name = info.Name.Trim();
        user.UpdatedAt = _clock.UtcNow;
        user = await _userRepository.UpdateAsync(user);
        return await ToInfoAsync(user);
    }

    public async Task<AuthResult> ConfirmEmailAsync(long userId, EmailVerificationConfirmInfo info)
    {
        var user = await _emailVerificationService.ConfirmAsync(userId, info);
        // Novo token sem a restrição (claim email_verified=true).
        return await BuildResultAsync(user, isNewUser: false);
    }

    public async Task<AuthResult> IssueTokenAsync(long userId) =>
        await BuildResultAsync(await RequireUserAsync(userId), isNewUser: false);

    public async Task<AuthResult> ChangePasswordAsync(long userId, PasswordUpdateInfo info)
    {
        await _passwordUpdateValidator.EnsureValidAsync(info);

        var user = await RequireUserAsync(userId);
        if (user.HasPassword)
        {
            if (string.IsNullOrEmpty(info.CurrentPassword))
                throw new Exceptions.ValidationException("currentPassword", "Informe a senha atual.");
            // 400 (não 401): o token é válido, só a senha atual está errada — o frontend não deve deslogar.
            if (_passwordHasher.VerifyHashedPassword(user, user.PasswordHash!, info.CurrentPassword) == PasswordVerificationResult.Failed)
                throw new Exceptions.ValidationException("currentPassword", "A senha atual está incorreta.");
        }

        user.PasswordHash = _passwordHasher.HashPassword(user, info.NewPassword);
        // 007 (R-06): encerra as outras sessões; a atual continua com o token novo devolvido aqui.
        user.SessionVersion++;
        user.UpdatedAt = _clock.UtcNow;
        user = await _userRepository.UpdateAsync(user);
        _sessionVersionStore.Invalidate(user.UserId);
        _logger.LogInformation("Senha alterada pela conta: usuário {UserId}; outras sessões encerradas.", user.UserId);
        return await BuildResultAsync(user, isNewUser: false);
    }

    /// <summary>Conta nova já validada (Google, convite com o mesmo email): boas-vindas uma única vez (T027).</summary>
    private async Task<User> SendWelcomeAsync(User user, DateTime now)
    {
        if (!await AccountEmails.EnqueueWelcomeAsync(_emailOutbox, user, now))
            return user;
        return await _userRepository.UpdateAsync(user);
    }

    /// <summary>Token de um usuário que não existe mais → 401.</summary>
    private async Task<User> RequireUserAsync(long userId) =>
        await _userRepository.GetByIdAsync(userId) ?? throw new UnauthorizedException();

    private async Task<AuthResult> BuildResultAsync(User user, bool isNewUser)
    {
        var (token, expiresAt) = _tokenService.Generate(user);
        return new AuthResult
        {
            Token = token,
            ExpiresAt = expiresAt,
            IsNewUser = isNewUser,
            User = await ToInfoAsync(user)
        };
    }

    private async Task<UserInfo> ToInfoAsync(User user)
    {
        var info = ToInfo(user);
        info.Onboarding = await _onboardingService.GetAsync(user);
        return info;
    }

    /// <summary>Dados da conta sem o assistente (que depende de consulta); <see cref="UserInfo.Onboarding"/> fica padrão.</summary>
    public static UserInfo ToInfo(User user) => new()
    {
        UserId = user.UserId,
        Name = user.Name,
        Email = user.Email,
        HasPassword = user.HasPassword,
        HasGoogle = user.HasGoogle,
        EmailVerified = user.EmailVerifiedAt != null,
        EmailVerificationRequired = user.EmailVerificationRequired
    };

    /// <summary>Convite ativo (não revogado, não expirado, com vagas) pelo token; ausente/inválido → nulo (cadastro normal).</summary>
    private async Task<Invitation?> FindActiveInvitationAsync(string? token, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(token))
            return null;
        var invitation = await _invitationRepository.GetByTokenAsync(token.Trim());
        return invitation != null && InvitationService.StatusOf(invitation, now) == Pontua.DTO.Invitations.InvitationStatuses.ACTIVE
            ? invitation
            : null;
    }

    private static CodedConflictException EmailInUse() =>
        new(CodedConflictException.EMAIL_IN_USE, EMAIL_IN_USE_MESSAGE);

    /// <summary>Nome do perfil Google; sem nome, a parte local do e-mail. Truncado ao limite da coluna.</summary>
    private static string DisplayName(string? googleName, string email)
    {
        var name = string.IsNullOrWhiteSpace(googleName) ? email.Split('@')[0] : googleName.Trim();
        return name.Length > UserRules.NAME_MAX_LENGTH ? name[..UserRules.NAME_MAX_LENGTH] : name;
    }
}
