using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pontua.DTO.Asaas;
using Pontua.DTO.Settings;
using Pontua.Infra.Interfaces.AppServices;

namespace Pontua.Infra.AppServices;

/// <summary>
/// Cliente da API REST v3 do Asaas (skill dotnet-asaas, R-01): <c>HttpClient</c> nomeado (<see cref="HTTP_CLIENT_NAME"/>,
/// URL do ambiente, timeout e <c>User-Agent</c> configurados no Startup), chave no header <c>access_token</c> por
/// requisição. Logs só com ids e códigos — nunca a chave, o corpo, o CPF/CNPJ ou a descrição crua do erro (SC-005).
/// </summary>
public class AsaasAppService : IAsaasAppService
{
    public const string HTTP_CLIENT_NAME = "Asaas";

    /// <summary>Cliente nomeado só para baixar o PDF do boleto (outro host, sem a chave de API) — 008, R-02.</summary>
    public const string DOWNLOAD_HTTP_CLIENT_NAME = "AsaasDownload";

    public const string ACCESS_TOKEN_HEADER = "access_token";

    /// <summary>Tamanho máximo aceito para o PDF do boleto.</summary>
    public const int MAX_BANK_SLIP_BYTES = 5 * 1024 * 1024;

    private const string ASAAS_DOMAIN = "asaas.com";

    private static readonly JsonSerializerOptions JSON_OPTIONS = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly AsaasSettings _settings;
    private readonly ILogger<AsaasAppService> _logger;

    public AsaasAppService(IHttpClientFactory httpClientFactory, IOptions<AsaasSettings> settings, ILogger<AsaasAppService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _settings = settings.Value;
        _logger = logger;
    }

    // ---------- Clientes ----------

    public async Task<AsaasCustomerInfo> CreateCustomerAsync(AsaasCustomerRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.CpfCnpj = OnlyDigits(request.CpfCnpj);
        var customer = await SendAsync<AsaasCustomerInfo>(HttpMethod.Post, "customers", request, cancellationToken);
        _logger.LogInformation("Asaas ({Environment}) criou o cliente {CustomerId}.", _settings.Environment, customer.Id);
        return customer;
    }

    public Task<AsaasCustomerInfo> UpdateCustomerAsync(string customerId, AsaasCustomerRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.CpfCnpj = OnlyDigits(request.CpfCnpj);
        return SendAsync<AsaasCustomerInfo>(HttpMethod.Put, $"customers/{Escape(customerId)}", request, cancellationToken);
    }

    public Task<AsaasCustomerInfo> UpdateCustomerNotificationsAsync(string customerId, bool notificationDisabled,
        CancellationToken cancellationToken = default) =>
        SendAsync<AsaasCustomerInfo>(HttpMethod.Put, $"customers/{Escape(customerId)}",
            new AsaasCustomerNotificationRequest { NotificationDisabled = notificationDisabled }, cancellationToken);

    public async Task<List<AsaasCustomerInfo>> FindCustomersByCpfCnpjAsync(string cpfCnpj, CancellationToken cancellationToken = default)
    {
        var list = await SendAsync<AsaasListResponse<AsaasCustomerInfo>>(HttpMethod.Get,
            $"customers?cpfCnpj={Uri.EscapeDataString(OnlyDigits(cpfCnpj))}", null, cancellationToken);
        return list.Data.Where(c => !c.Deleted).ToList();
    }

    // ---------- Assinaturas ----------

    public async Task<AsaasSubscriptionInfo> CreateSubscriptionAsync(AsaasSubscriptionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.HasCard)
            RequireRemoteIp(request.RemoteIp);
        // Nunca logar o request: pode conter número do cartão/CCV.
        var subscription = await SendAsync<AsaasSubscriptionInfo>(HttpMethod.Post, "subscriptions", request, cancellationToken);
        _logger.LogInformation("Asaas ({Environment}) criou a assinatura {SubscriptionId} ({BillingType}, {Cycle}).",
            _settings.Environment, subscription.Id, request.BillingType, request.Cycle);
        return subscription;
    }

    public Task<AsaasSubscriptionInfo> UpdateSubscriptionAsync(string subscriptionId, AsaasSubscriptionUpdateRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        object body = request;
        if (request.ClearEndDate)
        {
            // Nulos são omitidos no JSON; para remover a data final o campo vai explicitamente nulo.
            var node = JsonSerializer.SerializeToNode(request, JSON_OPTIONS)!.AsObject();
            node["endDate"] = null;
            body = node;
        }

        return SendAsync<AsaasSubscriptionInfo>(HttpMethod.Put, $"subscriptions/{Escape(subscriptionId)}", body, cancellationToken);
    }

    public async Task<AsaasSubscriptionInfo> UpdateSubscriptionCreditCardAsync(string subscriptionId, AsaasCreditCardPaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        RequireCard(request);
        RequireRemoteIp(request.RemoteIp);
        var subscription = await SendAsync<AsaasSubscriptionInfo>(HttpMethod.Put,
            $"subscriptions/{Escape(subscriptionId)}/creditCard", request, cancellationToken);
        _logger.LogInformation("Asaas ({Environment}) trocou o cartão da assinatura {SubscriptionId}.", _settings.Environment, subscriptionId);
        return subscription;
    }

    public async Task<AsaasSubscriptionInfo?> GetSubscriptionAsync(string subscriptionId, CancellationToken cancellationToken = default)
    {
        try
        {
            return await SendAsync<AsaasSubscriptionInfo>(HttpMethod.Get, $"subscriptions/{Escape(subscriptionId)}", null, cancellationToken);
        }
        catch (AsaasException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task DeleteSubscriptionAsync(string subscriptionId, CancellationToken cancellationToken = default)
    {
        try
        {
            await SendAsync<JsonElement>(HttpMethod.Delete, $"subscriptions/{Escape(subscriptionId)}", null, cancellationToken);
            _logger.LogInformation("Asaas ({Environment}) removeu a assinatura {SubscriptionId}.", _settings.Environment, subscriptionId);
        }
        catch (AsaasException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            // já removida
        }
    }

    public async Task<List<AsaasPaymentInfo>> ListSubscriptionPaymentsAsync(string subscriptionId, CancellationToken cancellationToken = default)
    {
        var list = await SendAsync<AsaasListResponse<AsaasPaymentInfo>>(HttpMethod.Get,
            $"subscriptions/{Escape(subscriptionId)}/payments", null, cancellationToken);
        return list.Data;
    }

    // ---------- Cobranças ----------

    public async Task<AsaasPaymentInfo?> GetPaymentAsync(string paymentId, CancellationToken cancellationToken = default)
    {
        try
        {
            return await SendAsync<AsaasPaymentInfo>(HttpMethod.Get, $"payments/{Escape(paymentId)}", null, cancellationToken);
        }
        catch (AsaasException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task DeletePaymentAsync(string paymentId, CancellationToken cancellationToken = default)
    {
        try
        {
            await SendAsync<JsonElement>(HttpMethod.Delete, $"payments/{Escape(paymentId)}", null, cancellationToken);
        }
        catch (AsaasException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            // já removida
        }
    }

    public async Task<AsaasPaymentInfo> RefundPaymentAsync(string paymentId, AsaasRefundRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var payment = await SendAsync<AsaasPaymentInfo>(HttpMethod.Post, $"payments/{Escape(paymentId)}/refund",
            request ?? new AsaasRefundRequest(), cancellationToken);
        _logger.LogInformation("Asaas ({Environment}) estornou a cobrança {PaymentId}.", _settings.Environment, paymentId);
        return payment;
    }

    public Task<AsaasPixQrCodeInfo> GetPixQrCodeAsync(string paymentId, CancellationToken cancellationToken = default) =>
        SendAsync<AsaasPixQrCodeInfo>(HttpMethod.Get, $"payments/{Escape(paymentId)}/pixQrCode", null, cancellationToken);

    public Task<AsaasBoletoInfo> GetBoletoAsync(string paymentId, CancellationToken cancellationToken = default) =>
        SendAsync<AsaasBoletoInfo>(HttpMethod.Get, $"payments/{Escape(paymentId)}/identificationField", null, cancellationToken);

    public async Task<AsaasPaymentInfo> PayWithCreditCardAsync(string paymentId, AsaasCreditCardPaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        RequireCard(request);
        RequireRemoteIp(request.RemoteIp);
        var payment = await SendAsync<AsaasPaymentInfo>(HttpMethod.Post, $"payments/{Escape(paymentId)}/payWithCreditCard",
            request, cancellationToken);
        _logger.LogInformation("Asaas ({Environment}) recebeu o cartão da cobrança {PaymentId}: status {Status}.",
            _settings.Environment, payment.Id, payment.Status);
        return payment;
    }

    public async Task<byte[]> DownloadBankSlipAsync(string bankSlipUrl, CancellationToken cancellationToken = default)
    {
        if (!IsAsaasHttpsUrl(bankSlipUrl, out var uri))
            throw new AsaasException("Asaas: endereço do boleto inválido.");

        var client = _httpClientFactory.CreateClient(DOWNLOAD_HTTP_CLIENT_NAME);
        HttpResponseMessage response;
        try
        {
            // Sem access_token: o PDF fica em outro host e a chave de API não sai para ele.
            response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Asaas ({Environment}) indisponível ao baixar o boleto: {Error}", _settings.Environment, ex.GetType().Name);
            throw new AsaasException("Asaas indisponível (rede ou tempo esgotado).", inner: ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Asaas ({Environment}) respondeu HTTP {Status} ao baixar o boleto.", _settings.Environment, (int)response.StatusCode);
                throw new AsaasException($"Asaas: HTTP {(int)response.StatusCode} ao baixar o boleto.", response.StatusCode);
            }

            if (response.Content.Headers.ContentLength > MAX_BANK_SLIP_BYTES)
                throw new AsaasException("Asaas: PDF do boleto maior que o permitido.", response.StatusCode);

            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            if (bytes.Length == 0 || bytes.Length > MAX_BANK_SLIP_BYTES || !IsPdf(bytes))
                throw new AsaasException("Asaas: o boleto não veio em PDF.", response.StatusCode);
            return bytes;
        }
    }

    // ---------- Cartão ----------

    public async Task<AsaasCreditCardResult> TokenizeCreditCardAsync(AsaasTokenizeCardRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        RequireRemoteIp(request.RemoteIp);
        var result = await SendAsync<AsaasCreditCardResult>(HttpMethod.Post, "creditCard/tokenizeCreditCard", request, cancellationToken);
        // Só bandeira; nunca o token nem o final completo do pedido.
        _logger.LogInformation("Asaas ({Environment}) tokenizou um cartão {Brand} do cliente {CustomerId}.",
            _settings.Environment, result.CreditCardBrand, request.Customer);
        return result;
    }

    // ---------- HTTP ----------

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? payload, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_settings.ApiKey))
            throw new AsaasException("Asaas__ApiKey não configurado.");

        var client = _httpClientFactory.CreateClient(HTTP_CLIENT_NAME);
        using var request = new HttpRequestMessage(method, path);
        if (payload != null)
            request.Content = JsonContent.Create(payload, payload.GetType(), options: JSON_OPTIONS);
        // Chave por requisição: nunca em DefaultRequestHeaders de um HttpClient compartilhado.
        request.Headers.TryAddWithoutValidation(ACCESS_TOKEN_HEADER, _settings.ApiKey.Trim());

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Asaas ({Environment}) indisponível em {Method} {Resource}: {Error}",
                _settings.Environment, method, ResourceOf(path), ex.GetType().Name);
            throw new AsaasException("Asaas indisponível (rede ou tempo esgotado).", inner: ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw await BuildExceptionAsync(method, path, response, cancellationToken);

            if (typeof(T) == typeof(JsonElement) && response.Content.Headers.ContentLength == 0)
                return default!;

            var body = await response.Content.ReadFromJsonAsync<T>(JSON_OPTIONS, cancellationToken);
            return body ?? throw new AsaasException($"Asaas: resposta vazia em {method} {ResourceOf(path)}.", response.StatusCode);
        }
    }

    private async Task<AsaasException> BuildExceptionAsync(HttpMethod method, string path, HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var status = response.StatusCode;
        AsaasErrorResponse? error = null;
        try
        {
            error = await response.Content.ReadFromJsonAsync<AsaasErrorResponse>(JSON_OPTIONS, cancellationToken);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            // corpo vazio ou não-JSON
        }

        var codes = error?.Errors?.Select(e => e.Code).Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!).ToList()
                    ?? new List<string>();
        // A descrição do Asaas pode ecoar dados pessoais ou do cartão: não vai ao log nem à exceção (008, FR-016).

        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            _logger.LogError("Asaas ({Environment}) recusou a chave em {Method} {Resource}: HTTP {Status}. Confira Asaas__ApiKey e Asaas__Environment.",
                _settings.Environment, method, ResourceOf(path), (int)status);
        else
            _logger.LogWarning("Asaas ({Environment}) respondeu HTTP {Status} em {Method} {Resource} com códigos {Codes}.",
                _settings.Environment, (int)status, method, ResourceOf(path), string.Join(",", codes));

        return status switch
        {
            HttpStatusCode.Unauthorized => new AsaasException(
                $"Asaas: chave de API inválida ou de outro ambiente (Environment = {_settings.Environment}).", status, codes),
            HttpStatusCode.Forbidden => new AsaasException(
                "Asaas: sem permissão para esta operação (verifique a conta e as permissões da chave).", status, codes),
            HttpStatusCode.NotFound => new AsaasException("Asaas: recurso não encontrado.", status, codes),
            (HttpStatusCode)429 => new AsaasException("Asaas: limite de requisições atingido.", status, codes),
            // 008 (FR-016): a descrição do Asaas nunca vira mensagem — só os códigos seguem adiante.
            HttpStatusCode.BadRequest => new AsaasException("Asaas: dados recusados (HTTP 400).", status, codes),
            _ => new AsaasException($"Asaas: HTTP {(int)status}.", status, codes)
        };
    }

    /// <summary>Recurso sem query string (a busca por CPF/CNPJ leva o documento na URL).</summary>
    private static string ResourceOf(string path)
    {
        var index = path.IndexOf('?');
        return index < 0 ? path : path[..index];
    }

    private static void RequireRemoteIp(string? remoteIp)
    {
        if (string.IsNullOrWhiteSpace(remoteIp))
            throw new ArgumentException("remoteIp é obrigatório em operação com cartão.", nameof(remoteIp));
    }

    private static void RequireCard(AsaasCreditCardPaymentRequest request)
    {
        var hasTypedCard = request.CreditCard != null && request.CreditCardHolderInfo != null;
        if (!hasTypedCard && string.IsNullOrWhiteSpace(request.CreditCardToken))
            throw new ArgumentException("Informe o cartão com o titular ou o token.", nameof(request));
    }

    /// <summary>URL absoluta HTTPS num domínio do Asaas (evita usar o servidor para buscar endereços arbitrários).</summary>
    public static bool IsAsaasHttpsUrl(string? url, out Uri uri)
    {
        uri = null!;
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var parsed) || parsed.Scheme != Uri.UriSchemeHttps)
            return false;
        var host = parsed.Host.ToLowerInvariant();
        if (host != ASAAS_DOMAIN && !host.EndsWith("." + ASAAS_DOMAIN, StringComparison.Ordinal))
            return false;
        uri = parsed;
        return true;
    }

    /// <summary>Assinatura <c>%PDF-</c> no início do conteúdo.</summary>
    private static bool IsPdf(byte[] bytes) =>
        bytes.Length >= 5 && bytes[0] == '%' && bytes[1] == 'P' && bytes[2] == 'D' && bytes[3] == 'F' && bytes[4] == '-';

    private static string Escape(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("Id do Asaas vazio.", nameof(id));
        return Uri.EscapeDataString(id.Trim());
    }

    private static string OnlyDigits(string? value) => value == null ? string.Empty : new string(value.Where(char.IsAsciiDigit).ToArray());
}
