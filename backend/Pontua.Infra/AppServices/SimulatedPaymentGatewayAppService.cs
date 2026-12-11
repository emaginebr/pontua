using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pontua.Domain.Services;
using Pontua.DTO.Payments;
using Pontua.DTO.Settings;
using Pontua.Infra.Interfaces.AppServices;

namespace Pontua.Infra.AppServices;

/// <summary>
/// Pagamento simulado (004 R-08; 005 R-02/R-09): só para desenvolvimento local e testes (FR-022), nunca em Production
/// nem como volta automática quando o provedor real falha. Nenhuma cobrança é feita e nada sai da máquina: aprova por padrão;
/// com <c>Payment:SimulatedResult = decline</c> recusa toda cobrança. Ids <c>sim-…</c>. Cartão (008): o número terminado
/// em <see cref="DECLINED_CARD_SUFFIX"/> é recusado (para testes); os demais são aprovados. Nada do cartão é logado além
/// da bandeira e do final.
/// </summary>
public class SimulatedPaymentGatewayAppService : IPaymentGatewayAppService
{
    public const string REFERENCE_PREFIX = "sim-";
    public const string DECLINED_MESSAGE = "Pagamento simulado recusado (Payment:SimulatedResult = decline).";

    /// <summary>Final do número de cartão que o simulado sempre recusa.</summary>
    public const string DECLINED_CARD_SUFFIX = "0002";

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
        var outcome = payment.Status == GatewayCodes.STATUS_CONFIRMED ? GatewayCardOutcome.Approved : GatewayCardOutcome.Refused;
        return Task.FromResult(new GatewaySubscriptionResult
        {
            ProviderSubscriptionId = subscriptionId,
            FirstPayment = payment,
            Outcome = outcome
        });
    }

    public Task UpdateSubscriptionAsync(string providerSubscriptionId, GatewaySubscriptionUpdate update) => Task.CompletedTask;

    /// <summary>Assinaturas simuladas não existem fora do Pontua.</summary>
    public Task<GatewaySubscriptionInfo?> GetSubscriptionAsync(string providerSubscriptionId) =>
        Task.FromResult<GatewaySubscriptionInfo?>(null);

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

    // ---------- 008: cartão ----------

    public Task<GatewayCardToken> TokenizeCardAsync(GatewayTokenizeRequest request) =>
        Task.FromResult(new GatewayCardToken
        {
            Token = $"{REFERENCE_PREFIX}tok-{Guid.NewGuid():N}",
            CardBrand = PaymentCardRules.DetectBrand(request.CreditCard.Number),
            CardLast4 = PaymentCardRules.Last4(request.CreditCard.Number)
        });

    public Task<GatewayCardResult> PayWithCardAsync(string providerPaymentId, GatewayCardPayment card)
    {
        var approved = Approves(card);
        _logger.LogInformation("Pagamento simulado {Result} da cobrança {Reference} no cartão.",
            approved ? "aprovado" : "recusado", providerPaymentId);
        var (brand, last4) = CardOf(card);
        return Task.FromResult(new GatewayCardResult
        {
            Outcome = approved ? GatewayCardOutcome.Approved : GatewayCardOutcome.Refused,
            Payment = approved
                ? new GatewayPaymentInfo
                {
                    ProviderPaymentId = providerPaymentId,
                    Status = GatewayCodes.STATUS_CONFIRMED,
                    Method = GatewayCodes.METHOD_CREDIT_CARD,
                    CardBrand = brand,
                    CardLast4 = last4
                }
                : null,
            CardBrand = brand,
            CardLast4 = last4
        });
    }

    public Task<GatewayCardResult> UpdateSubscriptionCardAsync(string providerSubscriptionId, GatewayCardPayment card)
    {
        var approved = Approves(card);
        var (brand, last4) = CardOf(card);
        return Task.FromResult(new GatewayCardResult
        {
            Outcome = approved ? GatewayCardOutcome.Approved : GatewayCardOutcome.Refused,
            CardBrand = brand,
            CardLast4 = last4
        });
    }

    /// <summary>Cobranças simuladas não têm boleto.</summary>
    public Task<byte[]?> GetBankSlipPdfAsync(string providerPaymentId) => Task.FromResult<byte[]?>(null);

    public Task DisableCustomerNotificationsAsync(string providerCustomerId) => Task.CompletedTask;

    /// <summary>Recusa com <c>SimulatedResult = decline</c> ou cartão digitado terminado em <see cref="DECLINED_CARD_SUFFIX"/>.</summary>
    private bool Approves(GatewayCardPayment? card) =>
        !_settings.Declines
        && !(card?.CreditCard != null && PaymentCardRules.OnlyDigits(card.CreditCard.Number).EndsWith(DECLINED_CARD_SUFFIX, StringComparison.Ordinal));

    private static (string? Brand, string? Last4) CardOf(GatewayCardPayment? card) =>
        card?.CreditCard == null
            ? (null, null)
            : (PaymentCardRules.DetectBrand(card.CreditCard.Number), PaymentCardRules.Last4(card.CreditCard.Number));

    private GatewayPaymentInfo Charge(GatewaySubscriptionRequest request)
    {
        var approved = Approves(request.Card);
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
            CardBrand = CardOf(request.Card).Brand,
            CardLast4 = CardOf(request.Card).Last4,
            FailureReason = approved ? null : DECLINED_MESSAGE
        };
    }
}
