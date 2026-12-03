using Pontua.DTO.Asaas;

namespace Pontua.Infra.Interfaces.AppServices;

/// <summary>
/// Cliente da API REST v3 do Asaas (skill dotnet-asaas, R-01). Falhas viram <see cref="AsaasException"/>; nada de
/// chave, token ou dado pessoal em log. Não há operação com dados de cartão (R-04).
/// </summary>
public interface IAsaasAppService
{
    // Clientes
    Task<AsaasCustomerInfo> CreateCustomerAsync(AsaasCustomerRequest request, CancellationToken cancellationToken = default);
    Task<AsaasCustomerInfo> UpdateCustomerAsync(string customerId, AsaasCustomerRequest request, CancellationToken cancellationToken = default);

    /// <summary><c>GET customers?cpfCnpj=</c>: clientes não excluídos com o documento.</summary>
    Task<List<AsaasCustomerInfo>> FindCustomersByCpfCnpjAsync(string cpfCnpj, CancellationToken cancellationToken = default);

    // Assinaturas
    Task<AsaasSubscriptionInfo> CreateSubscriptionAsync(AsaasSubscriptionRequest request, CancellationToken cancellationToken = default);
    Task<AsaasSubscriptionInfo> UpdateSubscriptionAsync(string subscriptionId, AsaasSubscriptionUpdateRequest request, CancellationToken cancellationToken = default);

    /// <summary>Remove a assinatura e as cobranças pendentes dela. Já removida (404) → sem erro.</summary>
    Task DeleteSubscriptionAsync(string subscriptionId, CancellationToken cancellationToken = default);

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
}
