namespace Pontua.Domain.Enums;

/// <summary>Tipos de email transacional (007, data-model.md › <c>email_messages.type</c>).</summary>
public enum EmailType
{
    VerificationCode = 1,
    PasswordReset = 2,
    PasswordResetGoogle = 3,
    PasswordChanged = 4,
    AccountCreated = 5,
    Invitation = 6,
    PlanUpgraded = 7,
    PlanDowngradeScheduled = 8,
    PlanDowngradeCanceled = 9
}

public static class EmailTypeExtensions
{
    /// <summary>Nome do template em <c>Pontua.Infra/EmailTemplates/</c> (R-04).</summary>
    public static string TemplateName(this EmailType type) => type switch
    {
        EmailType.VerificationCode => "email-verification-code",
        EmailType.PasswordReset => "password-reset",
        EmailType.PasswordResetGoogle => "password-reset-google",
        EmailType.PasswordChanged => "password-changed",
        EmailType.AccountCreated => "account-created",
        EmailType.Invitation => "invitation",
        EmailType.PlanUpgraded => "plan-upgraded",
        EmailType.PlanDowngradeScheduled => "plan-downgrade-scheduled",
        EmailType.PlanDowngradeCanceled => "plan-downgrade-canceled",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };

    /// <summary>
    /// O conteúdo carrega um segredo (código, link de redefinição): nunca vai ao outbox com payload — é enviado na hora
    /// (<c>IEmailOutbox.SendNowAsync</c>) e a linha em <c>email_messages</c> só registra tipo/destinatário/status (R-03).
    /// </summary>
    public static bool ContainsSecret(this EmailType type) =>
        type is EmailType.VerificationCode or EmailType.PasswordReset;
}
