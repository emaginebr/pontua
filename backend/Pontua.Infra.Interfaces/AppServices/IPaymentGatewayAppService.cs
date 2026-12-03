using Pontua.DTO.Payments;

namespace Pontua.Infra.Interfaces.AppServices;

/// <summary>
/// Gateway de pagamento (004, R-08). Nesta feature a implementação é simulada; a feature de pagamento real troca só a
/// implementação e o registro de DI, sem mexer nas regras de plano e limite (FR-021, SC-006).
/// </summary>
public interface IPaymentGatewayAppService
{
    /// <summary>Modo do gateway exposto ao app (<c>simulated</c>).</summary>
    string Mode { get; }

    /// <summary>Cobra um período do plano; devolve aprovado ou recusado com a referência da transação.</summary>
    Task<PaymentResponse> ChargeAsync(PaymentRequest request);
}
