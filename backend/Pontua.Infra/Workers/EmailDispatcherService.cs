using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pontua.Domain.Enums;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.DTO.Email;
using Pontua.DTO.Settings;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Infra.Workers;

/// <summary>
/// Entrega do outbox de emails (007, R-03): a cada <c>Email:DispatcherIntervalSeconds</c> (10 s) — ou logo após um
/// commit que enfileirou (<see cref="IEmailDispatchSignal"/>) — reserva até <c>Email:DispatcherBatchSize</c> (20)
/// mensagens com <c>FOR UPDATE SKIP LOCKED</c> (seguro com várias réplicas), renderiza, envia e marca <c>Sent</c>.
/// Erro transitório → nova tentativa com backoff de 1, 5, 15 e 60 min (ou o <c>Retry-After</c>, se maior) até
/// <see cref="EmailMessage.MAX_ATTEMPTS"/>; erro permanente ou tentativas esgotadas → <c>Failed</c>. A reserva dura
/// <see cref="LEASE_DURATION"/>: mensagem em <c>Sending</c> além disso (réplica caiu no meio) volta a ser elegível.
/// Logs só com id, tipo e categoria do erro.
/// </summary>
public sealed class EmailDispatcherService : BackgroundService
{
    public static readonly TimeSpan LEASE_DURATION = TimeSpan.FromMinutes(5);

    /// <summary>Espera após a 1ª, 2ª, 3ª e 4ª falha transitória.</summary>
    public static readonly TimeSpan[] BACKOFF =
    {
        TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(60)
    };

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IEmailDispatchSignal _signal;
    private readonly IClock _clock;
    private readonly EmailSettings _settings;
    private readonly ILogger<EmailDispatcherService> _logger;
    private bool _rendererMissingLogged;

    public EmailDispatcherService(
        IServiceScopeFactory scopeFactory,
        IEmailDispatchSignal signal,
        IClock clock,
        IOptions<EmailSettings> settings,
        ILogger<EmailDispatcherService> logger)
    {
        _scopeFactory = scopeFactory;
        _signal = signal;
        _clock = clock;
        _settings = settings.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(_settings.DispatcherIntervalSeconds);
        _logger.LogInformation("Dispatcher de emails ativo (a cada {Interval}s, lote de {Batch}).",
            _settings.DispatcherIntervalSeconds, _settings.DispatcherBatchSize);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // Lote cheio: provavelmente há mais devidas — segue sem esperar.
                while (await DispatchOnceAsync(stoppingToken) >= _settings.DispatcherBatchSize && !stoppingToken.IsCancellationRequested)
                {
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Banco fora do ar etc.: tenta na próxima volta. Só o tipo (a mensagem pode trazer a connection string).
                _logger.LogWarning("Dispatcher de emails: falha na varredura ({Error}).", ex.GetType().Name);
            }

            try
            {
                await _signal.WaitAsync(interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    /// <summary>Uma varredura: reserva um lote e entrega. Devolve quantas mensagens foram reservadas.</summary>
    public async Task<int> DispatchOnceAsync(CancellationToken cancellationToken = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var services = scope.ServiceProvider;

        // Sem renderizador registrado nada é reservado (as mensagens esperam pendentes, sem gastar tentativa).
        var renderer = services.GetService<IEmailTemplateRenderer>();
        if (renderer == null)
        {
            if (!_rendererMissingLogged)
                _logger.LogWarning("Dispatcher de emails: IEmailTemplateRenderer não registrado; mensagens ficam pendentes.");
            _rendererMissingLogged = true;
            return 0;
        }

        var repository = services.GetRequiredService<IEmailMessageRepository<EmailMessage>>();
        var emailAppService = services.GetRequiredService<IEmailAppService>();

        var now = _clock.UtcNow;
        var claimed = await repository.ClaimDueAsync(now, now.Add(LEASE_DURATION), _settings.DispatcherBatchSize, cancellationToken);
        foreach (var message in claimed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await DeliverAsync(message, repository, emailAppService, renderer, cancellationToken);
        }

        return claimed.Count;
    }

    private async Task DeliverAsync(EmailMessage message, IEmailMessageRepository<EmailMessage> repository,
        IEmailAppService emailAppService, IEmailTemplateRenderer renderer, CancellationToken cancellationToken)
    {
        EmailContentInfo content;
        try
        {
            var values = string.IsNullOrEmpty(message.Payload)
                ? new Dictionary<string, string>()
                : JsonSerializer.Deserialize<Dictionary<string, string>>(message.Payload) ?? new Dictionary<string, string>();
            content = renderer.Render(message.Type.TemplateName(), message.ToEmail, values);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or ArgumentException)
        {
            _logger.LogError("Email {EmailMessageId} ({Type}): falha ao renderizar ({Error}); marcado como falho.",
                message.EmailMessageId, message.Type, ex.GetType().Name);
            await repository.MarkFailedAsync(message.EmailMessageId, "template_error", cancellationToken);
            return;
        }

        try
        {
            var result = await emailAppService.SendAsync(new EmailMessageInfo
            {
                ToEmail = message.ToEmail,
                ToName = message.ToName,
                Subject = content.Subject,
                Html = content.Html,
                Text = content.Text,
                Template = message.Type.TemplateName(),
                ContainsSecret = message.Type.ContainsSecret()
            }, cancellationToken);

            await repository.MarkSentAsync(message.EmailMessageId, result.ProviderMessageId, _clock.UtcNow, cancellationToken);
            _logger.LogInformation("Email {EmailMessageId} ({Type}) enviado na tentativa {Attempt}.",
                message.EmailMessageId, message.Type, message.Attempts);
        }
        catch (EmailDeliveryException ex)
        {
            if (!ex.IsTransient || message.Attempts >= EmailMessage.MAX_ATTEMPTS)
            {
                await repository.MarkFailedAsync(message.EmailMessageId, ex.ErrorCode, cancellationToken);
                _logger.LogWarning("Email {EmailMessageId} ({Type}) falhou na tentativa {Attempt}: {Error}; marcado como falho.",
                    message.EmailMessageId, message.Type, message.Attempts, ex.ErrorCode);
                return;
            }

            var nextAttemptAt = _clock.UtcNow.Add(NextDelay(message.Attempts, ex.RetryAfterSeconds));
            await repository.MarkRetryAsync(message.EmailMessageId, nextAttemptAt, ex.ErrorCode, cancellationToken);
            _logger.LogWarning("Email {EmailMessageId} ({Type}) falhou na tentativa {Attempt}: {Error}; nova tentativa em {NextAttemptAt:o}.",
                message.EmailMessageId, message.Type, message.Attempts, ex.ErrorCode, nextAttemptAt);
        }
    }

    /// <summary>Backoff após a tentativa <paramref name="attempt"/> (1-based); respeita o <c>Retry-After</c> se for maior.</summary>
    public static TimeSpan NextDelay(int attempt, int? retryAfterSeconds = null)
    {
        var delay = BACKOFF[Math.Clamp(attempt - 1, 0, BACKOFF.Length - 1)];
        if (retryAfterSeconds is > 0 && TimeSpan.FromSeconds(retryAfterSeconds.Value) > delay)
            delay = TimeSpan.FromSeconds(retryAfterSeconds.Value);
        return delay;
    }
}
