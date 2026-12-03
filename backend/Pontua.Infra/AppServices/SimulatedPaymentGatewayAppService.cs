using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pontua.DTO.Payments;
using Pontua.DTO.Plans;
using Pontua.DTO.Settings;
using Pontua.Infra.Interfaces.AppServices;

namespace Pontua.Infra.AppServices;

/// <summary>
/// Pagamento simulado (004, R-08, FR-020/FR-023): nenhuma cobrança é feita. Aprova por padrão; com
/// <c>Payment:SimulatedResult = decline</c> recusa toda cobrança. Referência <c>sim-{guid}</c>.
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

    public string Mode => PlanCodes.PAYMENT_MODE_SIMULATED;

    public Task<PaymentResponse> ChargeAsync(PaymentRequest request)
    {
        var approved = !_settings.Declines;
        var reference = $"{REFERENCE_PREFIX}{Guid.NewGuid():N}";
        _logger.LogInformation(
            "Pagamento simulado {Result} para a empresa {CompanyId}: plano {Plan}/{Period}, {AmountCents} centavos ({Reference}).",
            approved ? "aprovado" : "recusado", request.CompanyId, request.Plan, request.BillingPeriod, request.AmountCents, reference);

        return Task.FromResult(new PaymentResponse
        {
            Approved = approved,
            Reference = reference,
            Message = approved ? null : DECLINED_MESSAGE
        });
    }
}
