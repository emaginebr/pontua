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
    public const string ACCESS_TOKEN_HEADER = "access_token";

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
        // A descrição é exibível ao usuário, mas pode ecoar dados pessoais: não vai ao log.
        var description = error?.Errors?.FirstOrDefault()?.Description;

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
            HttpStatusCode.BadRequest => new AsaasException($"Asaas: {description ?? "dados inválidos."}", status, codes,
                description: description),
            _ => new AsaasException($"Asaas: HTTP {(int)status}.", status, codes)
        };
    }

    /// <summary>Recurso sem query string (a busca por CPF/CNPJ leva o documento na URL).</summary>
    private static string ResourceOf(string path)
    {
        var index = path.IndexOf('?');
        return index < 0 ? path : path[..index];
    }

    private static string Escape(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("Id do Asaas vazio.", nameof(id));
        return Uri.EscapeDataString(id.Trim());
    }

    private static string OnlyDigits(string? value) => value == null ? string.Empty : new string(value.Where(char.IsAsciiDigit).ToArray());
}
