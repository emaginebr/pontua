using System.Net;
using Pontua.DTO.Email;
using Pontua.DTO.MailerSend;
using Pontua.DTO.Settings;
using Pontua.Infra.Interfaces.AppServices;

namespace Pontua.Infra.AppServices;

/// <summary>
/// <see cref="IEmailAppService"/> pela MailerSend (<c>Email:Provider = mailersend</c>, 007 R-01): converte a mensagem
/// renderizada no <c>POST /v1/email</c> e traduz as falhas em <see cref="EmailDeliveryException"/> — 401/403/422 e
/// "todos os destinatários suprimidos" são permanentes; timeout, 408, 429 e 5xx são transitórios.
/// </summary>
public class MailerSendEmailAppService : IEmailAppService
{
    private readonly IMailerSendAppService _mailerSend;

    public MailerSendEmailAppService(IMailerSendAppService mailerSend)
    {
        _mailerSend = mailerSend;
    }

    public string Provider => EmailSettings.PROVIDER_MAILERSEND;

    public async Task<EmailSendResult> SendAsync(EmailMessageInfo message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        MailerSendResult result;
        try
        {
            result = await _mailerSend.SendAsync(new MailerSendEmailInfo
            {
                To = new() { new MailerSendRecipientInfo { Email = message.ToEmail, Name = SafeName(message.ToName) } },
                Subject = message.Subject,
                Html = message.Html,
                Text = message.Text,
                Tags = string.IsNullOrWhiteSpace(message.Template) ? null : new() { message.Template },
                // Emails transacionais com código/link: sem rastreio de cliques (o link seria reescrito pela MailerSend).
                Settings = new MailerSendTrackingSettings { TrackClicks = false, TrackOpens = false }
            }, cancellationToken);
        }
        catch (MailerSendException ex)
        {
            var code = ex.StatusCode is { } status ? $"http_{(int)status}" : "unavailable";
            throw new EmailDeliveryException(code, ex.IsTransient, ex.RetryAfterSeconds, ex);
        }

        if (result.AllSuppressed)
            throw new EmailDeliveryException("all_suppressed", isTransient: false);
        return new EmailSendResult { ProviderMessageId = result.MessageId };
    }

    /// <summary>A MailerSend recusa <c>name</c> com <c>&lt;</c> ou <c>&gt;</c> (422): remove-os.</summary>
    private static string? SafeName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;
        var cleaned = name.Replace("<", string.Empty).Replace(">", string.Empty).Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }
}
