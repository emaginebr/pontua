using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pontua.DTO.Payments;
using Pontua.DTO.Settings;
using Pontua.Infra.Interfaces.AppServices;

namespace Pontua.Infra.AppServices;

/// <summary>
/// Pagamento simulado (004 R-08; 005 R-02/R-09): só para desenvolvimento local e testes (FR-022), nunca em Production
/// nem como volta automática quando o Asaas falha. Nenhuma cobrança é feita e nada sai da máquina: aprova por padrão;
/// com <c>Payment:SimulatedResult = decline</c> recusa toda cobrança. Ids <c>sim-…</c>.
/// </summary>
public class SimulatedPaymentGatewayAppService : IPaymentGatewayAppService
{
    public const string REFERENCE_PREFIX = "sim-";
    public const string DECLINED_MESSAGE = "Pagamento simulado recusado (Payment:SimulatedResult = decline).";

    private readonly PaymentSettings _settings;
    private readonly ILogger<SimulatedPaymentGatewayAppService> _logger;

    public SimulatedPaymentGatewayAppService(IOptions<PaymentSettings> settings, ILogger<SimulatedPaymentGatewayAppService> logger)
    {
        _settings = settings.Value;
        _logger = logger;
    }

    public string Mode => GatewayCodes.MODE_SIMULATED;

    public Task<string> EnsureCustomerAsync(GatewayCustomerRequest request) =>
        Task.FromResult(string.IsNullOrEmpty(request.ExistingCustomerId)
            ? $"{REFERENCE_PREFIX}cus-{request.CompanyId}"
            : request.ExistingCustomerId);

    public Task<GatewaySubscriptionResult> CreateSubscriptionAsync(GatewaySubscriptionRequest request)
    {
        var subscriptionId = $"{REFERENCE_PREFIX}sub-{Guid.NewGuid():N}";
        var payment = Charge(request);
        payment.ProviderSubscriptionId = subscriptionId;
        return Task.FromResult(new GatewaySubscriptionResult { ProviderSubscriptionId = subscriptionId, FirstPayment = payment });
    }

    public Task UpdateSubscriptionAsync(string providerSubscriptionId, GatewaySubscriptionUpdate update) => Task.CompletedTask;

    public Task<List<GatewayPaymentInfo>> ListSubscriptionPaymentsAsync(string providerSubscriptionId) =>
        Task.FromResult(new List<GatewayPaymentInfo>());

    public Task CancelSubscriptionAsync(string providerSubscriptionId) => Task.CompletedTask;

    /// <summary>As cobranças simuladas já nascem finais: não há o que consultar.</summary>
    public Task<GatewayPaymentInfo?> GetPaymentAsync(string providerPaymentId) => Task.FromResult<GatewayPaymentInfo?>(null);

    public Task CancelPaymentAsync(string providerPaymentId) => Task.CompletedTask;

    public Task RefundPaymentAsync(string providerPaymentId) => Task.CompletedTask;

    public Task<GatewayPaymentInstructions> GetPaymentInstructionsAsync(string providerPaymentId, string method) =>
        Task.FromResult(new GatewayPaymentInstructions());

    /// <summary>Renovação instantânea da 004: aprova ou recusa conforme a configuração.</summary>
    public Task<GatewayPaymentInfo?> ChargeRenewalAsync(GatewaySubscriptionRequest request) =>
        Task.FromResult<GatewayPaymentInfo?>(Charge(request));

    private GatewayPaymentInfo Charge(GatewaySubscriptionRequest request)
    {
        var approved = !_settings.Declines;
        var reference = $"{REFERENCE_PREFIX}{Guid.NewGuid():N}";
        _logger.LogInformation(
            "Pagamento simulado {Result} para a empresa {CompanyId}: plano {Plan}/{Period}, {AmountCents} centavos ({Reference}).",
            approved ? "aprovado" : "recusado", request.CompanyId, request.Plan, request.BillingPeriod, request.AmountCents, reference);

        return new GatewayPaymentInfo
        {
            ProviderPaymentId = reference,
            Status = approved ? GatewayCodes.STATUS_CONFIRMED : GatewayCodes.STATUS_DECLINED,
            Method = request.Method,
            AmountCents = request.AmountCents,
            DueDate = request.NextDueDate,
            FailureReason = approved ? null : DECLINED_MESSAGE
        };
    }
}
