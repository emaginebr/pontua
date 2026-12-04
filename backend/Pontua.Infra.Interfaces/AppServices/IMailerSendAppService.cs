using Pontua.DTO.MailerSend;

namespace Pontua.Infra.Interfaces.AppServices;

/// <summary>Cliente da API REST v1 da MailerSend (skill dotnet-mailersend; 007 usa só <c>POST email</c>).</summary>
public interface IMailerSendAppService
{
    /// <summary>Envia um email. Lança <see cref="MailerSendException"/> em qualquer falha (nunca devolve "false").</summary>
    Task<MailerSendResult> SendAsync(MailerSendEmailInfo email, CancellationToken cancellationToken = default);
}
