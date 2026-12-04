using Microsoft.Extensions.Http.Logging;
using Microsoft.Extensions.Logging;

namespace Pontua.Infra.AppServices;

/// <summary>
/// Log do <c>HttpClient</c> nomeado da MailerSend no lugar dos loggers padrão do <c>IHttpClientFactory</c> (removidos no
/// Startup com <c>RemoveAllLoggers()</c>): só método, caminho, status e duração — nunca headers (<c>Authorization</c>
/// com o token) nem corpo (destinatário, código, link de redefinição). Mesmo padrão do <see cref="AsaasHttpClientLogger"/>.
/// </summary>
public sealed class MailerSendHttpClientLogger : IHttpClientLogger
{
    private readonly ILogger<MailerSendHttpClientLogger> _logger;

    public MailerSendHttpClientLogger(ILogger<MailerSendHttpClientLogger> logger)
    {
        _logger = logger;
    }

    public object? LogRequestStart(HttpRequestMessage request) => null;

    public void LogRequestStop(object? context, HttpRequestMessage request, HttpResponseMessage response, TimeSpan elapsed)
    {
        _logger.LogInformation("MailerSend HTTP {Method} {Path} respondeu {Status} em {ElapsedMs:0}ms.",
            request.Method, AsaasHttpClientLogger.PathOf(request), (int)response.StatusCode, elapsed.TotalMilliseconds);
    }

    public void LogRequestFailed(object? context, HttpRequestMessage request, HttpResponseMessage? response, Exception exception,
        TimeSpan elapsed)
    {
        _logger.LogDebug("MailerSend HTTP {Method} {Path} falhou após {ElapsedMs:0}ms: {Error}.",
            request.Method, AsaasHttpClientLogger.PathOf(request), elapsed.TotalMilliseconds, exception.GetType().Name);
    }
}
