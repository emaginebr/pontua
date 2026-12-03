using Pontua.Domain.Models;
using Pontua.DTO.Payments;

namespace Pontua.Domain.Interfaces;

/// <summary>Resultado do tratamento de um aviso/consulta do provedor.</summary>
public enum PaymentEventOutcome
{
    /// <summary>A transição foi aplicada.</summary>
    Applied = 0,

    /// <summary>Cobrança conhecida, sem mudança (situação igual ou já final — idempotência).</summary>
    NoEffect = 1,

    /// <summary>Evento sem efeito no Pontua (tipo não tratado ou cobrança desconhecida).</summary>
    Ignored = 2,

    /// <summary>Id de evento já recebido (FR-015).</summary>
    Duplicate = 3,

    /// <summary>Erro de negócio registrado em <c>payment_webhook_events.error</c> (o webhook responde 200).</summary>
    Failed = 4
}

/// <summary>
/// Avisos do provedor (webhook) e reconciliação (005, R-05): a mesma transição, com a assinatura travada, aplicada uma
/// única vez (status final não muda).
/// </summary>
public interface IPaymentEventService
{
    /// <summary>
    /// Trata um aviso autenticado: confere a situação no provedor, grava o evento (id único) e aplica a transição na
    /// mesma transação. Repetido → <see cref="PaymentEventOutcome.Duplicate"/> sem efeito.
    /// </summary>
    Task<PaymentEventOutcome> HandleWebhookAsync(PaymentWebhookInfo info);

    /// <summary>Aplica a situação <paramref name="gatewayStatus"/> (códigos da porta) à cobrança, numa transação própria.</summary>
    Task<PaymentEventOutcome> ApplyAsync(string providerPaymentId, string gatewayStatus, bool synced = false);

    /// <summary>Consulta o provedor e aplica, se a cobrança está aberta e a última consulta passou de 30 s (R-05).</summary>
    Task<PaymentEventOutcome> ReconcileAsync(Payment payment);

    /// <summary>
    /// Reconcilia as cobranças abertas da empresa (leitura do plano). Falha do provedor não derruba a leitura. Devolve
    /// se alguma transição foi aplicada.
    /// </summary>
    Task<bool> ReconcileOpenPaymentsAsync(long companyId);
}
