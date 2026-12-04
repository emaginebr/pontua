namespace Pontua.Domain.Models;

public class User
{
    public long UserId { get; set; }
    public string Name { get; set; } = string.Empty;

    /// <summary>Sempre armazenado em minúsculas (ver <see cref="NormalizeEmail"/>).</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>Nulo quando a conta só usa o login Google. Nunca sai em DTOs.</summary>
    public string? PasswordHash { get; set; }

    public string? GoogleSubject { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    // ---------- 007: validação de email, sessões e assistente de cadastro ----------

    /// <summary>Email validado (código, link de redefinição, convite com o mesmo email ou conta Google nova).</summary>
    public DateTime? EmailVerifiedAt { get; set; }

    /// <summary>
    /// Só <c>true</c> em cadastro por email/senha da 007 sem convite correspondente; contas anteriores ficam
    /// <c>false</c> e nunca são obrigadas a validar (clarificação Q1).
    /// </summary>
    public bool EmailVerificationRequired { get; set; }

    /// <summary>Claim <c>sv</c> do JWT; incrementa na redefinição/troca de senha (encerra as outras sessões).</summary>
    public int SessionVersion { get; set; } = 1;

    /// <summary>Nulo = assistente de cadastro em andamento (contas anteriores à 007 foram preenchidas na migration).</summary>
    public DateTime? OnboardingCompletedAt { get; set; }

    /// <summary>Empresa criada no passo 3 do assistente (retomada dos passos 4–6).</summary>
    public long? OnboardingCompanyId { get; set; }

    /// <summary>Email de confirmação de conta já enfileirado (uma única vez).</summary>
    public DateTime? WelcomeEmailSentAt { get; set; }

    /// <summary>O acesso fica restrito a <c>api/auth/*</c> até validar o email (R-05).</summary>
    public bool IsEmailVerificationPending => EmailVerificationRequired && EmailVerifiedAt == null;

    public bool HasPassword => !string.IsNullOrEmpty(PasswordHash);

    public bool HasGoogle => !string.IsNullOrEmpty(GoogleSubject);

    public static string NormalizeEmail(string? email) =>
        (email ?? string.Empty).Trim().ToLowerInvariant();
}
