using Microsoft.Extensions.Http.Logging;
using Microsoft.Extensions.Logging;

namespace Pontua.Infra.AppServices;

/// <summary>
/// Log do <c>HttpClient</c> nomeado do Asaas no lugar dos loggers padrão do <c>IHttpClientFactory</c> (removidos no
/// Startup com <c>RemoveAllLoggers()</c>): só método, caminho sem query string, status e duração. Nunca a URL completa
/// (a busca de clientes leva o CPF/CNPJ na query), headers (<c>access_token</c>) nem corpo (SC-005). Não depende do
/// nível de log para proteger o dado: o dado simplesmente não entra na mensagem.
/// </summary>
public sealed class AsaasHttpClientLogger : IHttpClientLogger
{
    private readonly ILogger<AsaasHttpClientLogger> _logger;

    public AsaasHttpClientLogger(ILogger<AsaasHttpClientLogger> logger)
    {
        _logger = logger;
    }

    public object? LogRequestStart(HttpRequestMessage request) => null;

    public void LogRequestStop(object? context, HttpRequestMessage request, HttpResponseMessage response, TimeSpan elapsed)
    {
        _logger.LogInformation("Asaas HTTP {Method} {Path} respondeu {Status} em {ElapsedMs:0}ms.",
            request.Method, PathOf(request), (int)response.StatusCode, elapsed.TotalMilliseconds);
    }

    public void LogRequestFailed(object? context, HttpRequestMessage request, HttpResponseMessage? response, Exception exception,
        TimeSpan elapsed)
    {
        // Só o tipo da exceção: a mensagem pode trazer a URL. O AsaasAppService já registra a falha em Warning.
        _logger.LogDebug("Asaas HTTP {Method} {Path} falhou após {ElapsedMs:0}ms: {Error}.",
            request.Method, PathOf(request), elapsed.TotalMilliseconds, exception.GetType().Name);
    }

    /// <summary>Caminho absoluto sem query string nem fragmento (ex.: <c>/v3/customers</c>).</summary>
    public static string PathOf(HttpRequestMessage request)
    {
        var uri = request.RequestUri;
        if (uri == null)
            return string.Empty;
        if (uri.IsAbsoluteUri)
            return uri.AbsolutePath;
        var original = uri.OriginalString;
        var cut = original.IndexOfAny(new[] { '?', '#' });
        return cut < 0 ? original : original[..cut];
    }
}
