using Pontua.Domain.Models;
using Pontua.DTO.Payments;

namespace Pontua.Domain.Interfaces;

/// <summary>Resultado do tratamento de um aviso/consulta do provedor.</summary>
public enum PaymentEventOutcome
{
    /// <summary>A transição foi aplicada.</summary>
    Applied = 0,

    /// <summary>Cobrança conhecida, sem mudança (situação igual, já final ou já aplicada — idempotência).</summary>
    NoEffect = 1,

    /// <summary>Evento sem efeito no Pontua (tipo não tratado, sem cobrança ou assinatura que não é a vigente).</summary>
    Ignored = 2,

    /// <summary>Id de evento já recebido (FR-015).</summary>
    Duplicate = 3,

    /// <summary>Erro registrado em <c>payment_webhook_events.error</c> (o webhook responde 200).</summary>
    Failed = 4,

    /// <summary>
    /// 008 (R-04): confirmada no provedor com valor diferente do cobrado → cobrança em <c>Review</c>, nada liberado.
    /// </summary>
    AmountMismatch = 5,

    /// <summary>008: cobrança que o Pontua não conhece (outro ambiente, cobrança manual).</summary>
    UnknownPayment = 6
}

/// <summary>
/// Ponto único de aplicação de pagamento (005 R-05; 008 R-04): webhook, cartão aprovado na hora, leitura da cobrança
/// (polling) e conciliação passam por aqui. A cobrança é sempre relida no provedor, o valor confirmado é conferido e o
/// plano é aplicado uma única vez (<c>applied_at</c> atômico, com a assinatura travada).
/// </summary>
public interface IPaymentEventService
{
    /// <summary>Intervalo mínimo entre consultas ao provedor ao ler uma cobrança aberta (<c>Payments:PollingMinIntervalSeconds</c>).</summary>
    TimeSpan SyncInterval { get; }

    /// <summary>
    /// Trata um aviso autenticado: só <c>PAYMENT_*</c> com cobrança; confere a situação no provedor, grava o evento (id
    /// único) com o <c>outcome</c> e aplica a transição na mesma transação. Repetido →
    /// <see cref="PaymentEventOutcome.Duplicate"/> sem efeito. Não lança por erro de negócio nem de infraestrutura (o
    /// erro fica no evento, quando possível): o webhook responde sempre 200.
    /// </summary>
    Task<PaymentEventOutcome> HandleWebhookAsync(PaymentWebhookInfo info);

    /// <summary>
    /// Ponto único (R-04): relê a cobrança no provedor e aplica numa transação própria — confirmada com valor igual →
    /// aplica uma vez; valor diferente → <c>Review</c>. Provedor fora → <see cref="PaymentEventOutcome.NoEffect"/> (a
    /// conciliação tenta depois).
    /// </summary>
    Task<PaymentEventOutcome> ApplyAsync(string providerPaymentId, string? providerSubscriptionId = null);

    /// <summary>Relê e aplica (<see cref="ApplyAsync"/>) se a cobrança está aberta e a última consulta passou de <see cref="SyncInterval"/>.</summary>
    Task<PaymentEventOutcome> ReconcileAsync(Payment payment);

    /// <summary>
    /// Reconcilia as cobranças abertas da empresa (leitura do plano) e procura a renovação gerada pelo provedor perto do
    /// fim da vigência. Falha do provedor não derruba a leitura. Devolve se alguma transição foi aplicada.
    /// </summary>
    Task<bool> ReconcileOpenPaymentsAsync(long companyId);
}
