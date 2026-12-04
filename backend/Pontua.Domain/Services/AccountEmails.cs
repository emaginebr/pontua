using Pontua.Domain.Enums;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;

namespace Pontua.Domain.Services;

/// <summary>
/// Email de confirmação de criação de conta (<c>account-created</c>, 007 › FR-021, T027): uma única vez por conta,
/// garantido por <c>users.welcome_email_sent_at</c> e pela chave de dedupe <c>account-created:{userId}</c>.
/// <para>
/// Quem chama decide o momento: conta da 007 que acabou de validar o email (código, convite com o mesmo email, link de
/// redefinição, vínculo com o Google) ou conta nascida validada (Google novo, cadastro pelo convite com o mesmo email).
/// Contas anteriores à 007 (sem exigência de validação) não recebem boas-vindas ao redefinir a senha.
/// </para>
/// </summary>
public static class AccountEmails
{
    public static string WelcomeDedupeKey(long userId) => $"account-created:{userId}";

    /// <summary>
    /// Enfileira o <c>account-created</c> se ainda não foi enviado e o email está validado; marca
    /// <see cref="User.WelcomeEmailSentAt"/> (quem chama grava o usuário). Devolve se marcou.
    /// </summary>
    public static async Task<bool> EnqueueWelcomeAsync(IEmailOutbox outbox, User user, DateTime now)
    {
        if (user.WelcomeEmailSentAt != null || user.EmailVerifiedAt == null || user.UserId <= 0)
            return false;

        await outbox.EnqueueAsync(EmailType.AccountCreated, user.Email, user.Name,
            new Dictionary<string, string> { ["firstName"] = EmailValues.FirstName(user.Name) },
            dedupeKey: WelcomeDedupeKey(user.UserId), userId: user.UserId);
        user.WelcomeEmailSentAt = now;
        return true;
    }
}
