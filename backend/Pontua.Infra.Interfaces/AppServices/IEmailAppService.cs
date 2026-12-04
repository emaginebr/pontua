using Pontua.DTO.Email;

namespace Pontua.Infra.Interfaces.AppServices;

/// <summary>
/// Porta de envio de email (007, R-01/R-02). Recebe a mensagem já renderizada (assunto + HTML + texto) e só entrega.
/// Implementações: <c>MailerSendEmailAppService</c> (<c>Email:Provider = mailersend</c>) e <c>LogEmailAppService</c>
/// (<c>log</c>, padrão em dev/testes). Toda falha vira <see cref="EmailDeliveryException"/>.
/// </summary>
public interface IEmailAppService
{
    /// <summary><c>mailersend</c> ou <c>log</c>.</summary>
    string Provider { get; }

    Task<EmailSendResult> SendAsync(EmailMessageInfo message, CancellationToken cancellationToken = default);
}
