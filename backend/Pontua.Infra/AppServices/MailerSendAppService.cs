using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pontua.DTO.MailerSend;
using Pontua.DTO.Settings;
using Pontua.Infra.Interfaces.AppServices;

namespace Pontua.Infra.AppServices;

/// <summary>
/// Cliente da API REST v1 da MailerSend (skill dotnet-mailersend, 007 R-01): <c>HttpClient</c> nomeado
/// (<see cref="HTTP_CLIENT_NAME"/>, URL e timeout no Startup), token no header <c>Authorization</c> por requisição.
/// Logs só com o <c>x-message-id</c> e contagens — nunca o token, o destinatário, o assunto ou o corpo. Mensagens de
/// erro também não repetem o texto da MailerSend (no 422 ele pode citar o destinatário): só status e nomes de campo.
/// </summary>
public class MailerSendAppService : IMailerSendAppService
{
    public const string HTTP_CLIENT_NAME = "MailerSend";
    public const string RATE_LIMIT_CODE = "MS42903";
    public const string DAILY_QUOTA_CODE = "MS42901";

    private static readonly JsonSerializerOptions JSON_OPTIONS = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly MailerSendSettings _settings;
    private readonly ILogger<MailerSendAppService> _logger;

    public MailerSendAppService(IHttpClientFactory httpClientFactory, IOptions<MailerSendSettings> settings,
        ILogger<MailerSendAppService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task<MailerSendResult> SendAsync(MailerSendEmailInfo email, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);
        if (string.IsNullOrWhiteSpace(_settings.ApiToken))
            throw new MailerSendException("MailerSend:ApiToken não configurado.", HttpStatusCode.Unauthorized);

        email.From ??= new MailerSendRecipientInfo
        {
            Email = _settings.FromEmail.Trim(),
            Name = string.IsNullOrWhiteSpace(_settings.FromName) ? null : _settings.FromName.Trim()
        };

        var client = _httpClientFactory.CreateClient(HTTP_CLIENT_NAME);
        using var request = new HttpRequestMessage(HttpMethod.Post, "email")
        {
            Content = JsonContent.Create(email, options: JSON_OPTIONS)
        };
        // Token por requisição: nunca alterar DefaultRequestHeaders de um HttpClient compartilhado.
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.ApiToken.Trim());
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            // Sem a mensagem da exceção: pode trazer a URL ou detalhes de rede irrelevantes.
            var kind = ex is TaskCanceledException ? "timeout" : "falha de rede";
            _logger.LogWarning("MailerSend indisponível ({Kind}).", kind);
            throw new MailerSendException($"MailerSend indisponível ({kind}).", inner: ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw await BuildExceptionAsync(response, cancellationToken);

            var result = new MailerSendResult
            {
                MessageId = response.Headers.TryGetValues("x-message-id", out var ids) ? ids.FirstOrDefault() : null,
                Paused = response.Headers.TryGetValues("x-send-paused", out var paused)
                    && string.Equals(paused.FirstOrDefault(), "true", StringComparison.OrdinalIgnoreCase),
                QuotaRemaining = ReadIntHeader(response, "x-apiquota-remaining")
            };

            // 202 com JSON = avisos de supressão (SOME_SUPPRESSED / ALL_SUPPRESSED).
            if (response.Content.Headers.ContentType?.MediaType == "application/json")
            {
                MailerSendWarningResponse? warning = null;
                try
                {
                    warning = await response.Content.ReadFromJsonAsync<MailerSendWarningResponse>(JSON_OPTIONS, cancellationToken);
                }
                catch (JsonException)
                {
                    // corpo inesperado: o envio foi aceito mesmo assim
                }

                result.AllSuppressed = warning?.Warnings?.Any(w => w.Type == "ALL_SUPPRESSED") == true;
                result.SuppressedCount = warning?.Warnings?
                    .SelectMany(w => w.Recipients ?? new())
                    .Select(r => r.Email)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count() ?? 0;
                if (result.SuppressedCount > 0)
                    _logger.LogWarning("MailerSend suprimiu {Count} destinatário(s) da mensagem {MessageId} (todos: {AllSuppressed}).",
                        result.SuppressedCount, result.MessageId, result.AllSuppressed);
            }

            _logger.LogInformation("MailerSend aceitou a mensagem {MessageId} (pausada: {Paused}, cota restante: {Quota}).",
                result.MessageId, result.Paused, result.QuotaRemaining);
            return result;
        }
    }

    private static async Task<MailerSendException> BuildExceptionAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var status = response.StatusCode;
        MailerSendErrorInfo? error = null;
        try
        {
            error = await response.Content.ReadFromJsonAsync<MailerSendErrorInfo>(JSON_OPTIONS, cancellationToken);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            // corpo vazio ou não-JSON
        }

        var fields = error?.Errors?.Keys.ToList() ?? new List<string>();
        return (int)status switch
        {
            401 => new MailerSendException("MailerSend: token inválido (MailerSend:ApiToken).", status),
            403 => new MailerSendException("MailerSend: sem permissão para enviar (escopo do token, plano ou conta).", status),
            422 => new MailerSendException(
                fields.Count > 0
                    ? $"MailerSend recusou o email (422) nos campos: {string.Join(", ", fields)}."
                    : "MailerSend recusou o email (422).",
                status, errorFields: fields),
            429 => new MailerSendException(
                error?.Message?.Contains(DAILY_QUOTA_CODE, StringComparison.Ordinal) == true
                    ? "MailerSend: cota diária da API esgotada (429)."
                    : "MailerSend: limite de requisições por minuto atingido (429).",
                status,
                retryAfterSeconds: response.Headers.RetryAfter?.Delta is { } delta
                    ? (int)Math.Ceiling(delta.TotalSeconds)
                    : ReadIntHeader(response, "retry-after")),
            _ => new MailerSendException($"MailerSend: HTTP {(int)status}.", status)
        };
    }

    private static int? ReadIntHeader(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) && int.TryParse(values.FirstOrDefault(), out var value)
            ? value
            : null;
}
