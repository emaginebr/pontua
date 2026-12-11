using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Pontua.Domain.Enums;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.Domain.Validators;
using Pontua.DTO.Settings;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Tests.Domain.Support;

/// <summary>
/// Ambiente em memória dos serviços de conta da 007 (cadastro, código de verificação, assistente, recuperação de senha):
/// repositórios sobre listas, outbox que registra os envios e <see cref="TokenService"/> real (para conferir as claims).
/// </summary>
internal sealed class AuthTestContext
{
    public const string JWT_SECRET = "test-only-pontua-jwt-secret-with-more-than-32-bytes";
    public const string FRONTEND = "https://pontua.app";
    public const string PASSWORD = "senha-forte-123";

    public DateTime Now { get; set; } = new(2026, 12, 4, 15, 0, 0, DateTimeKind.Utc);

    public List<User> Users { get; } = new();
    public List<EmailVerification> Verifications { get; } = new();
    public List<PasswordReset> Resets { get; } = new();
    public List<Invitation> Invitations { get; } = new();
    public List<Payment> OpenPayments { get; } = new();

    /// <summary>Envios imediatos (tipo, destinatário, valores).</summary>
    public List<(EmailType Type, string To, IReadOnlyDictionary<string, string> Values)> SentNow { get; } = new();

    /// <summary>Emails enfileirados (tipo, destinatário, valores, dedupe).</summary>
    public List<(EmailType Type, string To, IReadOnlyDictionary<string, string> Values, string? DedupeKey)> Enqueued { get; } = new();

    /// <summary>Resultado dos envios imediatos (padrão: enviado).</summary>
    public EmailSendOutcome SendNowOutcome { get; set; } = EmailSendOutcome.Success;

    public Mock<IUserRepository<User>> UserRepository { get; } = new();
    public Mock<IEmailVerificationRepository<EmailVerification>> VerificationRepository { get; } = new();
    public Mock<IPasswordResetRepository<PasswordReset>> ResetRepository { get; } = new();
    public Mock<IInvitationRepository<Invitation>> InvitationRepository { get; } = new();
    public Mock<IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent, CompanySavedCard, PaymentReconciliationRun>> BillingRepository { get; } = new();
    public Mock<IEmailOutbox> Outbox { get; } = new();
    public Mock<ISessionVersionStore> SessionStore { get; } = new();
    public Mock<IUnitOfWork> UnitOfWork { get; } = new();
    public Mock<IGoogleTokenAppService> Google { get; } = new();
    public Mock<IClock> Clock { get; } = new();
    public PasswordHasher<User> Hasher { get; } = new();
    public IOptions<JwtSettings> Jwt { get; } = Options.Create(new JwtSettings { Secret = JWT_SECRET });

    public AuthTestContext()
    {
        Clock.Setup(c => c.UtcNow).Returns(() => Now);

        UserRepository.Setup(r => r.ExistsEmailAsync(It.IsAny<string>(), It.IsAny<long?>()))
            .ReturnsAsync((string email, long? except) => Users.Any(u => u.Email == User.NormalizeEmail(email) && u.UserId != except));
        UserRepository.Setup(r => r.GetByEmailAsync(It.IsAny<string>()))
            .ReturnsAsync((string email) => Users.FirstOrDefault(u => u.Email == User.NormalizeEmail(email)));
        UserRepository.Setup(r => r.GetByGoogleSubjectAsync(It.IsAny<string>()))
            .ReturnsAsync((string subject) => Users.FirstOrDefault(u => u.GoogleSubject == subject));
        UserRepository.Setup(r => r.GetByIdAsync(It.IsAny<long>()))
            .ReturnsAsync((long id) => Users.FirstOrDefault(u => u.UserId == id));
        UserRepository.Setup(r => r.InsertAsync(It.IsAny<User>())).ReturnsAsync((User user) =>
        {
            user.UserId = Users.Count + 1;
            Users.Add(user);
            return user;
        });
        UserRepository.Setup(r => r.UpdateAsync(It.IsAny<User>())).ReturnsAsync((User user) => user);

        VerificationRepository.Setup(r => r.InsertAsync(It.IsAny<EmailVerification>())).ReturnsAsync((EmailVerification v) =>
        {
            v.EmailVerificationId = Verifications.Count + 1;
            Verifications.Add(v);
            return v;
        });
        VerificationRepository.Setup(r => r.UpdateAsync(It.IsAny<EmailVerification>())).ReturnsAsync((EmailVerification v) => v);
        VerificationRepository.Setup(r => r.GetCurrentAsync(It.IsAny<long>())).ReturnsAsync((long userId) => Verifications
            .Where(v => v.UserId == userId && v.ConsumedAt == null && v.SupersededAt == null)
            .MaxBy(v => v.EmailVerificationId));
        VerificationRepository.Setup(r => r.GetLatestAsync(It.IsAny<long>())).ReturnsAsync((long userId) => Verifications
            .Where(v => v.UserId == userId).MaxBy(v => v.EmailVerificationId));
        VerificationRepository.Setup(r => r.CountSinceAsync(It.IsAny<long>(), It.IsAny<DateTime>()))
            .ReturnsAsync((long userId, DateTime since) => Verifications.Count(v => v.UserId == userId && v.CreatedAt >= since));
        VerificationRepository.Setup(r => r.GetOldestCreatedSinceAsync(It.IsAny<long>(), It.IsAny<DateTime>()))
            .ReturnsAsync((long userId, DateTime since) => Verifications
                .Where(v => v.UserId == userId && v.CreatedAt >= since).Select(v => (DateTime?)v.CreatedAt).Min());
        VerificationRepository.Setup(r => r.SupersedeOpenAsync(It.IsAny<long>(), It.IsAny<DateTime>()))
            .ReturnsAsync((long userId, DateTime now) =>
            {
                var open = Verifications.Where(v => v.UserId == userId && v.ConsumedAt == null && v.SupersededAt == null).ToList();
                open.ForEach(v => v.SupersededAt = now);
                return open.Count;
            });

        ResetRepository.Setup(r => r.InsertAsync(It.IsAny<PasswordReset>())).ReturnsAsync((PasswordReset reset) =>
        {
            reset.PasswordResetId = Resets.Count + 1;
            Resets.Add(reset);
            return reset;
        });
        ResetRepository.Setup(r => r.GetByTokenHashAsync(It.IsAny<string>()))
            .ReturnsAsync((string hash) => Resets.FirstOrDefault(r => r.TokenHash == hash));
        ResetRepository.Setup(r => r.CountSinceAsync(It.IsAny<long>(), It.IsAny<DateTime>()))
            .ReturnsAsync((long userId, DateTime since) => Resets.Count(r => r.UserId == userId && r.CreatedAt >= since));
        ResetRepository.Setup(r => r.SupersedeOpenAsync(It.IsAny<long>(), It.IsAny<DateTime>()))
            .ReturnsAsync((long userId, DateTime now) =>
            {
                var open = Resets.Where(r => r.UserId == userId && r.UsedAt == null && r.SupersededAt == null).ToList();
                open.ForEach(r => r.SupersededAt = now);
                return open.Count;
            });
        ResetRepository.Setup(r => r.TryMarkUsedAsync(It.IsAny<long>(), It.IsAny<DateTime>()))
            .ReturnsAsync((long id, DateTime now) =>
            {
                var reset = Resets.FirstOrDefault(r => r.PasswordResetId == id);
                if (reset == null || !reset.IsUsableAt(now))
                    return false;
                reset.UsedAt = now;
                return true;
            });

        InvitationRepository.Setup(r => r.GetByTokenAsync(It.IsAny<string>()))
            .ReturnsAsync((string token) => Invitations.FirstOrDefault(i => i.Token == token));
        BillingRepository.Setup(r => r.GetOpenChangeAttemptAsync(It.IsAny<long>()))
            .ReturnsAsync((long companyId) => OpenPayments.FirstOrDefault(p => p.CompanyId == companyId));

        Outbox.Setup(o => o.SendNowAsync(It.IsAny<EmailType>(), It.IsAny<string>(), It.IsAny<string?>(),
                It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<long?>(), It.IsAny<long?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((EmailType type, string to, string? _, IReadOnlyDictionary<string, string> values, long? _, long? _,
                CancellationToken _) =>
            {
                SentNow.Add((type, to, values));
                return SendNowOutcome;
            });
        Outbox.Setup(o => o.EnqueueAsync(It.IsAny<EmailType>(), It.IsAny<string>(), It.IsAny<string?>(),
                It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<string?>(), It.IsAny<long?>(), It.IsAny<long?>()))
            .ReturnsAsync((EmailType type, string to, string? _, IReadOnlyDictionary<string, string> values, string? dedupe,
                long? _, long? _) =>
            {
                if (dedupe != null && Enqueued.Any(e => e.DedupeKey == dedupe))
                    return false;
                Enqueued.Add((type, to, values, dedupe));
                return true;
            });
    }

    public User AddUser(string email, string? password = PASSWORD, string? googleSubject = null, bool legacy = true)
    {
        var user = new User
        {
            UserId = Users.Count + 1,
            Name = "Ana Souza",
            Email = User.NormalizeEmail(email),
            GoogleSubject = googleSubject,
            CreatedAt = Now,
            UpdatedAt = Now,
            // Conta anterior à 007: a migration preencheu onboarding_completed_at e não exige validação.
            OnboardingCompletedAt = legacy ? Now.AddMonths(-1) : null
        };
        if (password != null)
            user.PasswordHash = Hasher.HashPassword(user, password);
        Users.Add(user);
        return user;
    }

    public TokenService TokenService() => new(Jwt, Clock.Object);

    public OnboardingService OnboardingService() =>
        new(UserRepository.Object, BillingRepository.Object, Clock.Object, NullLogger<OnboardingService>.Instance);

    public EmailVerificationService VerificationService(ILogger<EmailVerificationService>? logger = null) =>
        new(UserRepository.Object, VerificationRepository.Object, Outbox.Object, UnitOfWork.Object, Clock.Object, Jwt,
            new EmailVerificationConfirmInfoValidator(), new EmailChangeInfoValidator(),
            logger ?? NullLogger<EmailVerificationService>.Instance);

    public AuthService AuthService(string googleClientId = "pontua-test.apps.googleusercontent.com",
        ILogger<EmailVerificationService>? verificationLogger = null) =>
        new(UserRepository.Object, Hasher, TokenService(), Google.Object,
            Options.Create(new GoogleSettings { ClientId = googleClientId }), Clock.Object,
            new RegisterInfoValidator(), new LoginInfoValidator(), new GoogleLoginInfoValidator(),
            new UserUpdateInfoValidator(), new PasswordUpdateInfoValidator(),
            VerificationService(verificationLogger), OnboardingService(), InvitationRepository.Object, SessionStore.Object,
            Outbox.Object, NullLogger<AuthService>.Instance);

    public PasswordResetService PasswordResetService(ILogger<PasswordResetService>? logger = null) =>
        new(UserRepository.Object, ResetRepository.Object, Hasher, Outbox.Object, UnitOfWork.Object, SessionStore.Object,
            Clock.Object, new CompanyClock(Clock.Object), Options.Create(new AppSettings { FrontendBaseUrl = FRONTEND + "/" }),
            new PasswordForgotInfoValidator(), new PasswordResetInfoValidator(),
            logger ?? NullLogger<PasswordResetService>.Instance);

    /// <summary>Último código enviado por email (capturado do outbox).</summary>
    public string LastCode => SentNow.Last(s => s.Type == EmailType.VerificationCode).Values["code"];
}
