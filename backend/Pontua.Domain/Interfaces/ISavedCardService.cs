using Pontua.Domain.Models;
using Pontua.DTO.Billing;

namespace Pontua.Domain.Interfaces;

/// <summary>
/// Cartão salvo da empresa (008, research R-10): um por empresa, token cifrado (<c>ISecretProtector</c>), ligado ao
/// cliente no provedor que o gerou. Sem <c>Security:SecretEncryptionKey</c> o recurso fica desligado
/// (<see cref="IsEnabled"/> falso: <c>saveCard</c> é ignorado). Nada do cartão vai a log, banco (exceto o token cifrado)
/// ou resposta.
/// </summary>
public interface ISavedCardService
{
    /// <summary>Há chave de cifragem: salvar e usar o cartão estão disponíveis.</summary>
    bool IsEnabled { get; }

    /// <summary><c>GET companies/{id}/saved-card</c> (só o responsável); sem cartão → nulo.</summary>
    Task<SavedCardInfo?> GetAsync(long companyId, long userId);

    /// <summary><c>DELETE companies/{id}/saved-card</c> (só o responsável; idempotente). Não mexe na assinatura.</summary>
    Task RemoveAsync(long companyId, long userId);

    /// <summary>Cartão salvo para o <c>PlanOverview</c> (sem checar acesso; o chamador já checou).</summary>
    Task<SavedCardInfo?> GetInfoAsync(long companyId, string timeZone);

    /// <summary>
    /// Monta o cartão da cobrança. <c>useSavedCard</c>: sem cartão → 400 <c>saved_card_unavailable</c>; cliente
    /// divergente de <paramref name="customerId"/> ou token ilegível → apaga e 400. <c>saveCard</c> (ligado): tokeniza
    /// antes com <paramref name="customerId"/>; falha → segue com o cartão digitado e <c>CardSaved = false</c>.
    /// Chame fora da transação (a tokenização vai ao provedor).
    /// </summary>
    Task<PreparedCard> PrepareAsync(long companyId, PaymentInsertInfo info, CompanyBillingProfile profile, string? customerId,
        string remoteIp);

    /// <summary>
    /// Grava o token novo (substitui o cartão anterior) depois que a cobrança foi aceita e marca
    /// <c>saved_card_on_payment</c> em <paramref name="sourcePaymentId"/>. Devolve o <c>cardSaved</c> final; falha ao
    /// gravar → <c>false</c> (nunca lança: a compra já foi feita).
    /// </summary>
    Task<bool?> SaveAsync(long companyId, long? userId, PreparedCard card, long? sourcePaymentId);

    /// <summary>
    /// A cobrança que salvou o cartão terminou sem pagamento (recusada, cancelada, vencida): apaga o cartão se ainda for o
    /// que ela salvou (mesma cobrança de origem, bandeira e final). <c>true</c> se apagou.
    /// </summary>
    Task<bool> ForgetIfSavedByAsync(Payment payment);

    /// <summary>Apaga o cartão salvo (troca do CPF/CNPJ do pagador). <c>true</c> se havia cartão.</summary>
    Task<bool> ForgetAsync(long companyId);
}
