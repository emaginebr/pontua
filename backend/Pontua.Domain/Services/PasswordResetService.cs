using System.Security.Cryptography;
using System.Text;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pontua.Domain.Enums;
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
/// Recuperação de senha (007, R-06; ver <see cref="IPasswordResetService"/>). Token de 32 bytes em base64url guardado só
/// como SHA-256; link <c>{App:FrontendBaseUrl}/redefinir-senha#token=…</c> (fragmento: não vai a logs de proxy). O pedido
/// nunca revela se a conta existe. Logs nunca têm email, token nem link.
/// </summary>
public class PasswordResetService : IPasswordResetService
{
    public const int TOKEN_BYTES = 32;
    public const int HOURLY_LIMIT = 5;
    public static readonly TimeSpan TOKEN_TTL = TimeSpan.FromHours(1);
    public static readonly TimeSpan HOURLY_WINDOW = TimeSpan.FromHours(1);
    public const string RESET_PATH = "/redefinir-senha#token=";

    private readonly IUserRepository<User> _userRepository;
    private readonly IPasswordResetRepository<PasswordReset> _resetRepository;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly IEmailOutbox _emailOutbox;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ISessionVersionStore _sessionVersionStore;
    private readonly IClock _clock;
    private readonly ICompanyClock _companyClock;
    private readonly AppSettings _appSettings;
    private readonly IValidator<PasswordForgotInfo> _forgotValidator;
    private readonly IValidator<PasswordResetInfo> _resetValidator;
    private readonly ILogger<PasswordResetService> _logger;

    public PasswordResetService(
        IUserRepository<User> userRepository,
        IPasswordResetRepository<PasswordReset> resetRepository,
        IPasswordHasher<User> passwordHasher,
        IEmailOutbox emailOutbox,
        IUnitOfWork unitOfWork,
        ISessionVersionStore sessionVersionStore,
        IClock clock,
        ICompanyClock companyClock,
        IOptions<AppSettings> appSettings,
        IValidator<PasswordForgotInfo> forgotValidator,
        IValidator<PasswordResetInfo> resetValidator,
        ILogger<PasswordResetService> logger)
    {
        _userRepository = userRepository;
        _resetRepository = resetRepository;
        _passwordHasher = passwordHasher;
        _emailOutbox = emailOutbox;
        _unitOfWork = unitOfWork;
        _sessionVersionStore = sessionVersionStore;
        _clock = clock;
        _companyClock = companyClock;
        _appSettings = appSettings.Value;
        _forgotValidator = forgotValidator;
        _resetValidator = resetValidator;
        _logger = logger;
    }

    public async Task ForgotAsync(PasswordForgotInfo info)
    {
        await _forgotValidator.EnsureValidAsync(info);

        var user = await _userRepository.GetByEmailAsync(User.NormalizeEmail(info.Email));
        if (user == null)
        {
            _logger.LogInformation("Recuperação de senha pedida para email sem conta; nada enviado.");
            return;
        }

        var now = _clock.UtcNow;
        var values = new Dictionary<string, string> { ["firstName"] = EmailValues.FirstName(user.Name) };

        if (!user.HasPassword)
        {
            // Conta só Google: nada a redefinir; orienta a entrar com o Google. Sem segredo → outbox (com novas
            // tentativas); a chave de dedupe por hora limita a um email por hora para a mesma conta.
            await _emailOutbox.EnqueueAsync(EmailType.PasswordResetGoogle, user.Email, user.Name, values,
                dedupeKey: $"password-reset-google:{user.UserId}:{now:yyyyMMddHH}", userId: user.UserId);
            _logger.LogInformation("Recuperação de senha pedida por conta só Google: usuário {UserId}.", user.UserId);
            return;
        }

        if (await _resetRepository.CountSinceAsync(user.UserId, now - HOURLY_WINDOW) >= HOURLY_LIMIT)
        {
            _logger.LogWarning("Recuperação de senha acima do limite por hora: usuário {UserId}; nada enviado.", user.UserId);
            return;
        }

        var token = GenerateToken();
        await _resetRepository.SupersedeOpenAsync(user.UserId, now);
        await _resetRepository.InsertAsync(new PasswordReset
        {
            UserId = user.UserId,
            TokenHash = HashToken(token),
            ExpiresAt = now + TOKEN_TTL,
            CreatedAt = now
        });

        values["resetUrl"] = BuildResetUrl(token);
        var outcome = await _emailOutbox.SendNowAsync(EmailType.PasswordReset, user.Email, user.Name, values, userId: user.UserId);
        if (outcome.Sent)
            _logger.LogInformation("Link de redefinição de senha enviado: usuário {UserId}.", user.UserId);
        else
            // A resposta continua genérica (anti-enumeração); a falha fica registrada sem o link.
            _logger.LogWarning("Link de redefinição de senha não enviado: usuário {UserId} ({Error}).", user.UserId, outcome.ErrorCode);
    }

    public async Task ResetAsync(PasswordResetInfo info)
    {
        await _resetValidator.EnsureValidAsync(info);

        var now = _clock.UtcNow;
        var reset = await _resetRepository.GetByTokenHashAsync(HashToken(info.Token.Trim()));
        if (reset == null || !reset.IsUsableAt(now))
            throw new PasswordResetInvalidException();
        var user = await _userRepository.GetByIdAsync(reset.UserId) ?? throw new PasswordResetInvalidException();

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            // UPDATE condicional: o mesmo link usado duas vezes ao mesmo tempo só passa uma.
            if (!await _resetRepository.TryMarkUsedAsync(reset.PasswordResetId, now))
                throw new PasswordResetInvalidException();
            await _resetRepository.SupersedeOpenAsync(user.UserId, now);

            var verificationWasPending = user.IsEmailVerificationPending;
            user.PasswordHash = _passwordHasher.HashPassword(user, info.Password);
            user.SessionVersion++;          // encerra as sessões abertas (FR-019)
            user.EmailVerifiedAt ??= now;   // o link prova a posse da caixa (FR-020)
            user.UpdatedAt = now;
            // Conta da 007 que valida o email por aqui: boas-vindas uma única vez (T027). Contas anteriores não.
            if (verificationWasPending)
                await AccountEmails.EnqueueWelcomeAsync(_emailOutbox, user, now);
            user = await _userRepository.UpdateAsync(user);

            await _emailOutbox.EnqueueAsync(EmailType.PasswordChanged, user.Email, user.Name,
                new Dictionary<string, string>
                {
                    ["firstName"] = EmailValues.FirstName(user.Name),
                    ["changedAt"] = EmailValues.DateTime(_companyClock, now, EmailValues.BRASILIA_TIME_ZONE)
                },
                dedupeKey: $"password-changed:{reset.PasswordResetId}", userId: user.UserId);

            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }

        _sessionVersionStore.Invalidate(user.UserId);
        _logger.LogInformation("Senha redefinida pelo link: usuário {UserId}; sessões encerradas.", user.UserId);
    }

    /// <summary>32 bytes aleatórios em base64url sem padding (43 caracteres).</summary>
    public static string GenerateToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(TOKEN_BYTES)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>SHA-256 hex minúsculo (64 caracteres) — o que vai para <c>password_resets.token_hash</c>.</summary>
    public static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    private string BuildResetUrl(string token) =>
        (_appSettings.FrontendBaseUrl ?? string.Empty).Trim().TrimEnd('/') + RESET_PATH + token;
}
