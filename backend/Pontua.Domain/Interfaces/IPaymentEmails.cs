using Pontua.Domain.Models;

namespace Pontua.Domain.Interfaces;

/// <summary>
/// Avisos de cobrança do próprio Pontua (008, research R-06), enfileirados no outbox da 007 na transação corrente, com
/// link para a página do plano (nunca para uma página do provedor). Destinatários: e-mail de cobrança da empresa e o
/// responsável, sem duplicar. Um aviso por cobrança e destinatário (chave de dedupe). Sem CPF/CNPJ nem dados de cartão.
/// </summary>
public interface IPaymentEmails
{
    /// <summary><c>payment-created</c>: renovação gerada no PIX ou boleto (cartão é cobrado sozinho).</summary>
    Task RenewalCreatedAsync(Payment payment);

    /// <summary><c>payment-confirmed</c>: renovação confirmada.</summary>
    Task RenewalConfirmedAsync(Payment payment);

    /// <summary><c>payment-overdue</c>: renovação vencida (empresa bloqueada) — uma vez por cobrança.</summary>
    Task RenewalOverdueAsync(Payment payment);

    /// <summary><c>payment-refused</c>: cartão da renovação recusado.</summary>
    Task RenewalRefusedAsync(Payment payment);
}
