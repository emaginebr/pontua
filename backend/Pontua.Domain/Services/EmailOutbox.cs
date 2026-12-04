using System.Text.Json;
using Microsoft.Extensions.Logging;
using Pontua.Domain.Enums;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.DTO.Email;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>
/// Outbox de emails (007, R-03; ver <see cref="IEmailOutbox"/>). Logs só com id, tipo e categoria do erro — nunca o
/// destinatário completo, os valores do template, o código ou o link.
/// </summary>
public class EmailOutbox : IEmailOutbox
{
    public const int INLINE_MAX_ATTEMPTS = 3;

    /// <summary>Espera antes da 2ª e da 3ª tentativa do envio imediato (curta: o usuário está esperando a resposta).</summary>
    public static readonly TimeSpan[] INLINE_RETRY_DELAYS = { TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(600) };

    private readonly IEmailMessageRepository<EmailMessage> _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IEmailDispatchSignal _signal;
    private readonly IEmailAppService _emailAppService;
    private readonly IEmailTemplateRenderer _renderer;
    private readonly IClock _clock;
    private readonly ILogger<EmailOutbox> _logger;

    public EmailOutbox(
        IEmailMessageRepository<EmailMessage> repository,
        IUnitOfWork unitOfWork,
        IEmailDispatchSignal signal,
        IEmailAppService emailAppService,
        IEmailTemplateRenderer renderer,
        IClock clock,
        ILogger<EmailOutbox> logger)
    {
        _repository = repository;
        _unitOfWork = unitOfWork;
        _signal = signal;
        _emailAppService = emailAppService;
        _renderer = renderer;
        _clock = clock;
        _logger = logger;
    }

    public async Task<bool> EnqueueAsync(EmailType type, string toEmail, string? toName, IReadOnlyDictionary<string, string> values,
        string? dedupeKey = null, long? companyId = null, long? userId = null)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (type.ContainsSecret())
            throw new InvalidOperationException($"{type} carrega segredo: use SendNowAsync (o outbox não guarda segredos).");
        if (string.IsNullOrWhiteSpace(toEmail))
            throw new ArgumentException("Destinatário obrigatório.", nameof(toEmail));

        var now = _clock.UtcNow;
        var message = new EmailMessage
        {
            Type = type,
            ToEmail = User.NormalizeEmail(toEmail),
            ToName = NormalizeName(toName),
            Payload = JsonSerializer.Serialize(values),
            Status = EmailStatus.Pending,
            NextAttemptAt = now,
            CompanyId = companyId,
            UserId = userId,
            DedupeKey = string.IsNullOrWhiteSpace(dedupeKey) ? null : dedupeKey,
            CreatedAt = now
        };

        if (!await _repository.TryInsertAsync(message))
        {
            _logger.LogInformation("Email {Type} já enfileirado antes (dedupe); nada a fazer.", type);
            return false;
        }

        _logger.LogInformation("Email {Type} enfileirado: mensagem {EmailMessageId}.", type, message.EmailMessageId);
        // O dispatcher só enxerga a linha depois do commit; sem transação aberta ela já está gravada.
        if (_unitOfWork.HasActiveTransaction)
            _unitOfWork.AfterCommit(() =>
            {
                _signal.Notify();
                return Task.CompletedTask;
            });
        else
            _signal.Notify();
        return true;
    }

    public async Task<EmailSendOutcome> SendNowAsync(EmailType type, string toEmail, string? toName,
        IReadOnlyDictionary<string, string> values, long? companyId = null, long? userId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(values);
        var recipient = User.NormalizeEmail(toEmail);
        var name = NormalizeName(toName);
        var attempts = 0;
        string? providerMessageId = null;
        string? error = null;

        EmailContentInfo? content = null;
        try
        {
            content = _renderer.Render(type.TemplateName(), recipient, values);
        }
        catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException or ArgumentException)
        {
            // A mensagem da exceção pode citar um valor; registra só o tipo.
            error = "template_error";
            _logger.LogError("Email {Type}: falha ao renderizar o template ({Error}).", type, ex.GetType().Name);
        }

        if (content != null)
        {
            var message = new EmailMessageInfo
            {
                ToEmail = recipient,
                ToName = name,
                Subject = content.Subject,
                Html = content.Html,
                Text = content.Text,
                Template = type.TemplateName(),
                ContainsSecret = type.ContainsSecret()
            };

            while (attempts < INLINE_MAX_ATTEMPTS)
            {
                if (attempts > 0)
                    await Task.Delay(INLINE_RETRY_DELAYS[Math.Min(attempts - 1, INLINE_RETRY_DELAYS.Length - 1)], cancellationToken);
                attempts++;
                try
                {
                    providerMessageId = (await _emailAppService.SendAsync(message, cancellationToken)).ProviderMessageId;
                    error = null;
                    break;
                }
                catch (EmailDeliveryException ex)
                {
                    error = ex.ErrorCode;
                    if (!ex.IsTransient)
                        break;
                }
            }
        }

        var now = _clock.UtcNow;
        var sent = error == null;
        await _repository.TryInsertAsync(new EmailMessage
        {
            Type = type,
            ToEmail = recipient,
            ToName = name,
            Payload = null, // R-03: o segredo nunca é gravado
            Status = sent ? EmailStatus.Sent : EmailStatus.Failed,
            Attempts = attempts,
            NextAttemptAt = now,
            ProviderMessageId = providerMessageId,
            LastError = error,
            CompanyId = companyId,
            UserId = userId,
            CreatedAt = now,
            SentAt = sent ? now : null
        });

        if (sent)
        {
            _logger.LogInformation("Email {Type} enviado na hora (tentativas: {Attempts}).", type, attempts);
            return EmailSendOutcome.Success;
        }

        _logger.LogWarning("Email {Type} não enviado após {Attempts} tentativa(s): {Error}.", type, attempts, error);
        return new EmailSendOutcome(false, error);
    }

    private static string? NormalizeName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;
        var trimmed = name.Trim();
        return trimmed.Length <= 120 ? trimmed : trimmed[..120];
    }
}
