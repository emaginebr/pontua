using Pontua.DTO.Asaas;

namespace Pontua.Infra.Interfaces.AppServices;

/// <summary>
/// Cliente da API REST v3 do Asaas (skill dotnet-asaas; 005 R-01, 008 R-01). Falhas viram <see cref="AsaasException"/>;
/// nada de chave, token, dado de cartão ou dado pessoal em log. Dados de cartão só trafegam na requisição (008, R-09).
/// </summary>
public interface IAsaasAppService
{
    // Clientes
    Task<AsaasCustomerInfo> CreateCustomerAsync(AsaasCustomerRequest request, CancellationToken cancellationToken = default);
    Task<AsaasCustomerInfo> UpdateCustomerAsync(string customerId, AsaasCustomerRequest request, CancellationToken cancellationToken = default);

    /// <summary><c>PUT customers/{id}</c> só com <c>notificationDisabled</c> (008, R-06).</summary>
    Task<AsaasCustomerInfo> UpdateCustomerNotificationsAsync(string customerId, bool notificationDisabled, CancellationToken cancellationToken = default);

    /// <summary><c>GET customers?cpfCnpj=</c>: clientes não excluídos com o documento.</summary>
    Task<List<AsaasCustomerInfo>> FindCustomersByCpfCnpjAsync(string cpfCnpj, CancellationToken cancellationToken = default);

    // Assinaturas
    Task<AsaasSubscriptionInfo> CreateSubscriptionAsync(AsaasSubscriptionRequest request, CancellationToken cancellationToken = default);
    Task<AsaasSubscriptionInfo> UpdateSubscriptionAsync(string subscriptionId, AsaasSubscriptionUpdateRequest request, CancellationToken cancellationToken = default);

    /// <summary><c>GET subscriptions/{id}</c>; 404 → nulo.</summary>
    Task<AsaasSubscriptionInfo?> GetSubscriptionAsync(string subscriptionId, CancellationToken cancellationToken = default);

    /// <summary>Remove a assinatura e as cobranças pendentes dela. Já removida (404) → sem erro.</summary>
    Task DeleteSubscriptionAsync(string subscriptionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// <c>PUT subscriptions/{id}/creditCard</c>: troca o cartão das renovações (cartão digitado + titular, ou token) —
    /// exige <c>remoteIp</c>.
    /// </summary>
    Task<AsaasSubscriptionInfo> UpdateSubscriptionCreditCardAsync(string subscriptionId, AsaasCreditCardPaymentRequest request,
        CancellationToken cancellationToken = default);

    /// <summary><c>GET subscriptions/{id}/payments</c>.</summary>
    Task<List<AsaasPaymentInfo>> ListSubscriptionPaymentsAsync(string subscriptionId, CancellationToken cancellationToken = default);

    // Cobranças
    /// <summary>404 → nulo.</summary>
    Task<AsaasPaymentInfo?> GetPaymentAsync(string paymentId, CancellationToken cancellationToken = default);

    /// <summary>Já removida (404) → sem erro.</summary>
    Task DeletePaymentAsync(string paymentId, CancellationToken cancellationToken = default);

    Task<AsaasPaymentInfo> RefundPaymentAsync(string paymentId, AsaasRefundRequest? request = null, CancellationToken cancellationToken = default);
    Task<AsaasPixQrCodeInfo> GetPixQrCodeAsync(string paymentId, CancellationToken cancellationToken = default);
    Task<AsaasBoletoInfo> GetBoletoAsync(string paymentId, CancellationToken cancellationToken = default);

    /// <summary><c>POST payments/{id}/payWithCreditCard</c>: paga uma cobrança existente com cartão ou token.</summary>
    Task<AsaasPaymentInfo> PayWithCreditCardAsync(string paymentId, AsaasCreditCardPaymentRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Baixa o PDF do boleto (<c>bankSlipUrl</c>, só HTTPS em domínio do Asaas) pelo HttpClient nomeado de downloads, sem
    /// enviar a chave de API. Não é PDF → <see cref="AsaasException"/>.
    /// </summary>
    Task<byte[]> DownloadBankSlipAsync(string bankSlipUrl, CancellationToken cancellationToken = default);

    // Cartão
    /// <summary><c>POST creditCard/tokenizeCreditCard</c> (008, R-10) — exige <c>remoteIp</c>.</summary>
    Task<AsaasCreditCardResult> TokenizeCreditCardAsync(AsaasTokenizeCardRequest request, CancellationToken cancellationToken = default);
}
