using Pontua.DTO.Payments;
using Pontua.Infra.Interfaces.AppServices;

namespace Pontua.Infra.AppServices;

/// <summary>
/// Pagamento desligado (008, R-07): provedor real configurado sem chave de API. A API sobe (inclusive em Production) e o
/// ponto, a leitura e o que não cobra seguem funcionando; toda chamada ao provedor falha como indisponível
/// (<see cref="PaymentGatewayFailureKind.Unavailable"/>), que o domínio traduz para <c>PaymentUnavailableException</c> →
/// 503 <c>payment_unavailable</c> nas ações que cobram, e as leituras que só reconciliam toleram (como uma queda do
/// provedor). A renovação na virada não cobra aqui (a recorrência é do provedor).
/// </summary>
public class DisabledPaymentGatewayAppService : IPaymentGatewayAppService
{
    public const string DISABLED_MESSAGE = "Pagamento desligado (sem chave de API).";

    public string Mode => GatewayCodes.MODE_DISABLED;

    public Task<string> EnsureCustomerAsync(GatewayCustomerRequest request) => Unavailable<string>();

    public Task<GatewaySubscriptionResult> CreateSubscriptionAsync(GatewaySubscriptionRequest request) => Unavailable<GatewaySubscriptionResult>();

    public Task UpdateSubscriptionAsync(string providerSubscriptionId, GatewaySubscriptionUpdate update) => Unavailable<bool>();

    public Task<GatewaySubscriptionInfo?> GetSubscriptionAsync(string providerSubscriptionId) => Unavailable<GatewaySubscriptionInfo?>();

    public Task<List<GatewayPaymentInfo>> ListSubscriptionPaymentsAsync(string providerSubscriptionId) => Unavailable<List<GatewayPaymentInfo>>();

    public Task CancelSubscriptionAsync(string providerSubscriptionId) => Unavailable<bool>();

    public Task<GatewayPaymentInfo?> GetPaymentAsync(string providerPaymentId) => Unavailable<GatewayPaymentInfo?>();

    public Task CancelPaymentAsync(string providerPaymentId) => Unavailable<bool>();

    public Task RefundPaymentAsync(string providerPaymentId) => Unavailable<bool>();

    public Task<GatewayPaymentInstructions> GetPaymentInstructionsAsync(string providerPaymentId, string method) =>
        Unavailable<GatewayPaymentInstructions>();

    /// <summary>Como no provedor real: a renovação é da assinatura recorrente, nada a cobrar na virada.</summary>
    public Task<GatewayPaymentInfo?> ChargeRenewalAsync(GatewaySubscriptionRequest request) =>
        Task.FromResult<GatewayPaymentInfo?>(null);

    public Task<GatewayCardToken> TokenizeCardAsync(GatewayTokenizeRequest request) => Unavailable<GatewayCardToken>();

    public Task<GatewayCardResult> PayWithCardAsync(string providerPaymentId, GatewayCardPayment card) => Unavailable<GatewayCardResult>();

    public Task<GatewayCardResult> UpdateSubscriptionCardAsync(string providerSubscriptionId, GatewayCardPayment card) =>
        Unavailable<GatewayCardResult>();

    public Task<byte[]?> GetBankSlipPdfAsync(string providerPaymentId) => Unavailable<byte[]?>();

    public Task DisableCustomerNotificationsAsync(string providerCustomerId) => Unavailable<bool>();

    private static Task<T> Unavailable<T>() =>
        Task.FromException<T>(new PaymentGatewayFailureException(PaymentGatewayFailureKind.Unavailable, DISABLED_MESSAGE));
}
