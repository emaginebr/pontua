using Pontua.DTO.Payments;

namespace Pontua.Infra.Interfaces.AppServices;

/// <summary>
/// Porta de pagamento (005, R-02): assinatura recorrente + cobranças assíncronas. O domínio não conhece o provedor
/// (Asaas ou simulado). Falhas → <see cref="PaymentGatewayFailureException"/>. Nenhum método recebe dados de cartão
/// (R-04). Chamadas a provedores remotos nunca devem ocorrer com a trava da assinatura retida (plan.md › Fluxos-chave).
/// </summary>
public interface IPaymentGatewayAppService
{
    /// <summary><c>simulated</c>, <c>sandbox</c> ou <c>production</c> (<see cref="GatewayCodes"/>).</summary>
    string Mode { get; }

    /// <summary>Cria ou reaproveita (e atualiza) o cliente da empresa; devolve o id dele no provedor (FR-002).</summary>
    Task<string> EnsureCustomerAsync(GatewayCustomerRequest request);

    /// <summary>Cria a assinatura do plano e devolve a 1ª cobrança (a da contratação, R-03).</summary>
    Task<GatewaySubscriptionResult> CreateSubscriptionAsync(GatewaySubscriptionRequest request);

    /// <summary>Ajusta valor, ciclo, meio ou data final da assinatura (R-03).</summary>
    Task UpdateSubscriptionAsync(string providerSubscriptionId, GatewaySubscriptionUpdate update);

    /// <summary>Cobranças da assinatura (renovações geradas pelo provedor — reconciliação sem webhook, R-05).</summary>
    Task<List<GatewayPaymentInfo>> ListSubscriptionPaymentsAsync(string providerSubscriptionId);

    /// <summary>Cancela a assinatura e as cobranças pendentes dela; já cancelada → sem erro.</summary>
    Task CancelSubscriptionAsync(string providerSubscriptionId);

    /// <summary>Situação atual da cobrança (reconciliação e conferência do webhook, R-05); inexistente → nulo.</summary>
    Task<GatewayPaymentInfo?> GetPaymentAsync(string providerPaymentId);

    /// <summary>Cancela uma cobrança pendente; já cancelada → sem erro.</summary>
    Task CancelPaymentAsync(string providerPaymentId);

    /// <summary>Estorno total (FR-016: pago depois de cancelado).</summary>
    Task RefundPaymentAsync(string providerPaymentId);

    /// <summary>PIX (payload + QR) ou boleto (linha digitável + PDF) da cobrança; cartão → vazio (usa a fatura).</summary>
    Task<GatewayPaymentInstructions> GetPaymentInstructionsAsync(string providerPaymentId, string method);

    /// <summary>
    /// Cobrança síncrona de um período na virada (004). Provedores com recorrência própria (Asaas) devolvem nulo: a
    /// renovação chega como cobrança da assinatura pelo webhook (R-03). Só o simulado cobra aqui.
    /// </summary>
    Task<GatewayPaymentInfo?> ChargeRenewalAsync(GatewaySubscriptionRequest request);
}
