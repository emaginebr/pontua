using System.Security.Cryptography;
using System.Text;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Validators;
using Pontua.DTO.Auth;
using Pontua.DTO.Settings;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>
/// Código de verificação de email (007; ver <see cref="IEmailVerificationService"/>). Ordem do envio: gera o código,
/// envia e só então grava (substituindo os anteriores) — se o provedor falhar nada é gravado, o código anterior continua
/// valendo e a pessoa pode tentar de novo sem esperar os 60 s. Logs só com o id do usuário.
/// </summary>
public class EmailVerificationService : IEmailVerificationService
{
    public const int CODE_LENGTH = 6;
    public const int HOURLY_LIMIT = 5;
    public static readonly TimeSpan CODE_TTL = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan RESEND_INTERVAL = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan HOURLY_WINDOW = TimeSpan.FromHours(1);

    /// <summary>Rótulo da derivação da chave HMAC a partir do <c>Jwt:Secret</c> (separa os usos do segredo).</summary>
    private const string KEY_LABEL = "pontua/email-verification/v1";

    private readonly IUserRepository<User> _userRepository;
    private readonly IEmailVerificationRepository<EmailVerification> _verificationRepository;
    private readonly IEmailOutbox _emailOutbox;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;
    private readonly IValidator<EmailVerificationConfirmInfo> _confirmValidator;
    private readonly IValidator<EmailChangeInfo> _changeValidator;
    private readonly ILogger<EmailVerificationService> _logger;
    private readonly byte[] _hmacKey;

    public EmailVerificationService(
        IUserRepository<User> userRepository,
        IEmailVerificationRepository<EmailVerification> verificationRepository,
        IEmailOutbox emailOutbox,
        IUnitOfWork unitOfWork,
        IClock clock,
        IOptions<JwtSettings> jwtSettings,
        IValidator<EmailVerificationConfirmInfo> confirmValidator,
        IValidator<EmailChangeInfo> changeValidator,
        ILogger<EmailVerificationService> logger)
    {
        _userRepository = userRepository;
        _verificationRepository = verificationRepository;
        _emailOutbox = emailOutbox;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _confirmValidator = confirmValidator;
        _changeValidator = changeValidator;
        _logger = logger;
        _hmacKey = DeriveKey(jwtSettings.Value.Secret);
    }

    public async Task<bool> SendInitialCodeAsync(User user)
    {
        try
        {
            await IssueAndSendAsync(user, _clock.UtcNow);
            return true;
        }
        catch (EmailUnavailableException)
        {
            return false; // a conta fica criada; a tela oferece reenviar (contrato › register)
        }
    }

    public async Task<EmailVerificationSentInfo> SendCodeAsync(long userId)
    {
        var user = await RequireUserAsync(userId);
        EnsureNotVerified(user);

        var now = _clock.UtcNow;
        await EnsureHourlyLimitAsync(user.UserId, now);
        var latest = await _verificationRepository.GetLatestAsync(user.UserId);
        if (latest != null && now - latest.CreatedAt < RESEND_INTERVAL)
            throw new TooManyRequestsException(TooManyRequestsException.VERIFICATION_RESEND_TOO_SOON,
                "Aguarde um pouco para pedir outro código.", Seconds(latest.CreatedAt + RESEND_INTERVAL - now));

        return await IssueAndSendAsync(user, now);
    }

    public async Task<User> ConfirmAsync(long userId, EmailVerificationConfirmInfo info)
    {
        await _confirmValidator.EnsureValidAsync(info);
        var user = await RequireUserAsync(userId);
        EnsureNotVerified(user);

        var now = _clock.UtcNow;
        var current = await _verificationRepository.GetCurrentAsync(user.UserId);
        // Sem código vigente (nunca enviado, ou de outro email após a troca): é preciso pedir outro.
        if (current == null || !string.Equals(current.Email, user.Email, StringComparison.Ordinal))
            throw VerificationCodeException.Expired();
        if (current.IsLocked)
            throw VerificationCodeException.Locked();
        if (current.ExpiresAt <= now)
            throw VerificationCodeException.Expired();

        if (!Matches(current.CodeHash, ComputeHash(user.UserId, info.Code.Trim())))
        {
            current.Attempts++;
            await _verificationRepository.UpdateAsync(current);
            _logger.LogInformation("Código de verificação incorreto: usuário {UserId}, tentativa {Attempt}.", user.UserId, current.Attempts);
            if (current.IsLocked)
                throw VerificationCodeException.Locked();
            throw VerificationCodeException.Invalid(EmailVerification.MAX_ATTEMPTS - current.Attempts);
        }

        // Validação e boas-vindas (account-created, uma única vez — T027) na mesma transação.
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            current.ConsumedAt = now;
            await _verificationRepository.UpdateAsync(current);
            user.EmailVerifiedAt = now;
            user.UpdatedAt = now;
            await AccountEmails.EnqueueWelcomeAsync(_emailOutbox, user, now);
            user = await _userRepository.UpdateAsync(user);
            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }

        _logger.LogInformation("Email validado por código: usuário {UserId}.", user.UserId);
        return user;
    }

    public async Task<EmailVerificationSentInfo> ChangeEmailAsync(long userId, EmailChangeInfo info)
    {
        await _changeValidator.EnsureValidAsync(info);
        var user = await RequireUserAsync(userId);
        // Só enquanto a validação está pendente (FR-015): trocar o email de conta validada não passa por aqui.
        if (!user.IsEmailVerificationPending)
            throw AlreadyVerified();

        var email = User.NormalizeEmail(info.Email);
        var now = _clock.UtcNow;
        if (email != user.Email)
        {
            if (await _userRepository.ExistsEmailAsync(email, user.UserId))
                throw new CodedConflictException(CodedConflictException.EMAIL_IN_USE, AuthService.EMAIL_IN_USE_MESSAGE);
            // O limite por hora vale também aqui (evita usar a troca para disparar emails); o intervalo de 60 s não — o
            // código vai para outra caixa e a pessoa costuma corrigir um erro de digitação logo em seguida.
            await EnsureHourlyLimitAsync(user.UserId, now);
            user.Email = email;
            user.UpdatedAt = now;
            user = await _userRepository.UpdateAsync(user);
            // Os códigos do email anterior deixam de valer mesmo que o envio ao novo falhe.
            await _verificationRepository.SupersedeOpenAsync(user.UserId, now);
            _logger.LogInformation("Email trocado antes da validação: usuário {UserId}.", user.UserId);
            return await IssueAndSendAsync(user, now);
        }

        return await SendCodeAsync(user.UserId);
    }

    /// <summary>HMAC-SHA256 (hex minúsculo, 64 caracteres) de <c>{userId}:{code}</c>.</summary>
    public string ComputeHash(long userId, string code) =>
        Convert.ToHexString(HMACSHA256.HashData(_hmacKey, Encoding.UTF8.GetBytes($"{userId}:{code}"))).ToLowerInvariant();

    /// <summary>Código numérico de <see cref="CODE_LENGTH"/> dígitos (CSPRNG).</summary>
    public static string GenerateCode() =>
        RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);

    private async Task<EmailVerificationSentInfo> IssueAndSendAsync(User user, DateTime now)
    {
        var code = GenerateCode();
        var outcome = await _emailOutbox.SendNowAsync(EmailType.VerificationCode, user.Email, user.Name,
            new Dictionary<string, string> { ["firstName"] = EmailValues.FirstName(user.Name), ["code"] = code },
            userId: user.UserId);
        if (!outcome.Sent)
        {
            _logger.LogWarning("Código de verificação não enviado: usuário {UserId} ({Error}).", user.UserId, outcome.ErrorCode);
            throw new EmailUnavailableException();
        }

        await _verificationRepository.SupersedeOpenAsync(user.UserId, now);
        await _verificationRepository.InsertAsync(new EmailVerification
        {
            UserId = user.UserId,
            Email = user.Email,
            CodeHash = ComputeHash(user.UserId, code),
            ExpiresAt = now + CODE_TTL,
            CreatedAt = now
        });
        _logger.LogInformation("Código de verificação enviado: usuário {UserId}.", user.UserId);

        return new EmailVerificationSentInfo
        {
            ResendAvailableInSeconds = (int)RESEND_INTERVAL.TotalSeconds,
            SentTo = EmailMask.Mask(user.Email)
        };
    }

    private async Task EnsureHourlyLimitAsync(long userId, DateTime now)
    {
        var since = now - HOURLY_WINDOW;
        if (await _verificationRepository.CountSinceAsync(userId, since) < HOURLY_LIMIT)
            return;
        var oldest = await _verificationRepository.GetOldestCreatedSinceAsync(userId, since) ?? now;
        throw new TooManyRequestsException(TooManyRequestsException.VERIFICATION_HOURLY_LIMIT,
            "Você pediu muitos códigos. Aguarde para pedir outro.", Seconds(oldest + HOURLY_WINDOW - now));
    }

    private static void EnsureNotVerified(User user)
    {
        if (user.EmailVerifiedAt != null)
            throw AlreadyVerified();
    }

    private static CodedConflictException AlreadyVerified() =>
        new(CodedConflictException.EMAIL_ALREADY_VERIFIED, CodedConflictException.EMAIL_ALREADY_VERIFIED_MESSAGE);

    private async Task<User> RequireUserAsync(long userId) =>
        await _userRepository.GetByIdAsync(userId) ?? throw new UnauthorizedException();

    private static int Seconds(TimeSpan span) => Math.Max(1, (int)Math.Ceiling(span.TotalSeconds));

    private static bool Matches(string storedHex, string computedHex) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(storedHex), Encoding.ASCII.GetBytes(computedHex));

    private static byte[] DeriveKey(string? secret) =>
        HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret ?? string.Empty), Encoding.UTF8.GetBytes(KEY_LABEL));
}
