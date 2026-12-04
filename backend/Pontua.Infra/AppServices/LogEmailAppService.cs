using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Pontua.Domain.Services;
using Pontua.DTO.Email;
using Pontua.DTO.Settings;
using Pontua.Infra.Interfaces.AppServices;

namespace Pontua.Infra.AppServices;

/// <summary>
/// <see cref="IEmailAppService"/> sem envio (<c>Email:Provider = log</c>, padrão em dev/testes; 007 R-02): registra
/// o tipo (template) e o destinatário mascarado — nunca o assunto, que pode ter nomes. O texto do email — que pode ter o código de verificação ou o link de
/// redefinição — só vai ao log em <c>Development</c>, para testar o fluxo localmente. Guarda as últimas mensagens em
/// memória (singleton) para testes.
/// </summary>
public class LogEmailAppService : IEmailAppService
{
    public const int MAX_KEPT_MESSAGES = 50;

    private readonly ILogger<LogEmailAppService> _logger;
    private readonly bool _showContent;
    private readonly ConcurrentQueue<EmailMessageInfo> _messages = new();

    /// <param name="showContentInLog">Só <c>true</c> em Development (decidido no Startup).</param>
    public LogEmailAppService(ILogger<LogEmailAppService> logger, bool showContentInLog)
    {
        _logger = logger;
        _showContent = showContentInLog;
    }

    public string Provider => EmailSettings.PROVIDER_LOG;

    /// <summary>Últimas mensagens "enviadas" (mais antiga primeiro).</summary>
    public IReadOnlyList<EmailMessageInfo> Messages => _messages.ToList();

    public EmailMessageInfo? LastMessage => _messages.LastOrDefault();

    public Task<EmailSendResult> SendAsync(EmailMessageInfo message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        _messages.Enqueue(message);
        while (_messages.Count > MAX_KEPT_MESSAGES && _messages.TryDequeue(out _))
        {
        }

        // O assunto não vai ao log: em convite e plano ele leva nome de pessoa, empresa e plano (README dos emails).
        if (_showContent)
            _logger.LogInformation("Email (modo log, Development) {Template} para {To}:\n{Text}",
                message.Template, EmailMask.Mask(message.ToEmail), message.Text);
        else
            _logger.LogInformation("Email (modo log, não enviado) {Template} para {To}.",
                message.Template, EmailMask.Mask(message.ToEmail));
        return Task.FromResult(new EmailSendResult());
    }
}
