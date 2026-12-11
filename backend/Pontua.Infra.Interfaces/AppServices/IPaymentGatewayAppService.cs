using Pontua.DTO.Payments;

namespace Pontua.Infra.Interfaces.AppServices;

/// <summary>
/// Porta de pagamento (005, R-02; 008, R-01): assinatura recorrente + cobranças, com cartão digitado ou salvo (token)
/// no próprio Pontua. O domínio não conhece o provedor (real, simulado ou desligado). Falhas →
/// <see cref="PaymentGatewayFailureException"/>; recusas de cartão voltam como <see cref="GatewayCardOutcome"/>. Dados de
/// cartão nunca são gravados nem logados. Chamadas a provedores remotos nunca devem ocorrer com a trava da assinatura
/// retida (plan.md › Fluxos-chave).
/// </summary>
public interface IPaymentGatewayAppService
{
    /// <summary><c>simulated</c>, <c>sandbox</c>, <c>production</c> ou <c>disabled</c> (<see cref="GatewayCodes"/>).</summary>
    string Mode { get; }

    /// <summary>Cria ou reaproveita (e atualiza) o cliente da empresa; devolve o id dele no provedor (FR-002).</summary>
    Task<string> EnsureCustomerAsync(GatewayCustomerRequest request);

    /// <summary>
    /// Cria a assinatura do plano e devolve a 1ª cobrança (a da contratação, R-03). Com <see cref="GatewaySubscriptionRequest.Card"/>
    /// a 1ª cobrança é capturada na criação (008): <see cref="GatewaySubscriptionResult.Outcome"/> diz se foi aprovada, está
    /// em análise, foi recusada ou se os dados foram rejeitados (nos dois últimos a assinatura não existe).
    /// </summary>
    Task<GatewaySubscriptionResult> CreateSubscriptionAsync(GatewaySubscriptionRequest request);

    /// <summary>Ajusta valor, ciclo, meio ou data final da assinatura (R-03).</summary>
    Task UpdateSubscriptionAsync(string providerSubscriptionId, GatewaySubscriptionUpdate update);

    /// <summary>
    /// Assinatura como está no provedor (valor e próximo vencimento — rotina diária da conciliação, 008 R-05); inexistente →
    /// nulo.
    /// </summary>
    Task<GatewaySubscriptionInfo?> GetSubscriptionAsync(string providerSubscriptionId);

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

    /// <summary>PIX (payload + QR) ou boleto (linha digitável) da cobrança; cartão → vazio.</summary>
    Task<GatewayPaymentInstructions> GetPaymentInstructionsAsync(string providerPaymentId, string method);

    /// <summary>
    /// Cobrança síncrona de um período na virada (004). Provedores com recorrência própria devolvem nulo: a
    /// renovação chega como cobrança da assinatura pelo webhook (R-03). Só o simulado cobra aqui.
    /// </summary>
    Task<GatewayPaymentInfo?> ChargeRenewalAsync(GatewaySubscriptionRequest request);

    // ---------- 008: cartão no próprio Pontua ----------

    /// <summary>Tokeniza o cartão para o cartão salvo (R-10). Falha → <see cref="PaymentGatewayFailureException"/>.</summary>
    Task<GatewayCardToken> TokenizeCardAsync(GatewayTokenizeRequest request);

    /// <summary>Paga uma cobrança existente (renovação vencida) com cartão digitado ou token (R-01).</summary>
    Task<GatewayCardResult> PayWithCardAsync(string providerPaymentId, GatewayCardPayment card);

    /// <summary>Troca o cartão das renovações da assinatura (R-01).</summary>
    Task<GatewayCardResult> UpdateSubscriptionCardAsync(string providerSubscriptionId, GatewayCardPayment card);

    /// <summary>
    /// PDF do boleto relido no provedor a cada pedido (proxy, R-02); nulo quando a cobrança não é boleto ou não tem PDF.
    /// </summary>
    Task<byte[]?> GetBankSlipPdfAsync(string providerPaymentId);

    /// <summary>Desliga e-mails/SMS do provedor para o cliente (os e-mails são do Pontua, R-06).</summary>
    Task DisableCustomerNotificationsAsync(string providerCustomerId);
}
