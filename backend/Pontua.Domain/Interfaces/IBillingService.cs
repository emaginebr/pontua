using Pontua.DTO.Billing;

namespace Pontua.Domain.Interfaces;

/// <summary>Dados de cobrança e cobranças da empresa (005); tudo só para o responsável (FR-018).</summary>
public interface IBillingService
{
    /// <summary>Dados de cobrança (CPF/CNPJ mascarado); sem perfil → 404.</summary>
    Task<BillingProfileInfo> GetProfileAsync(long companyId, long userId);

    /// <summary>
    /// Cria ou atualiza os dados de cobrança (FR-001). <c>cpfCnpj</c> obrigatório na criação; vazio na atualização
    /// mantém o atual. Cliente já criado no provedor é atualizado junto (R-07).
    /// </summary>
    Task<BillingProfileInfo> SaveProfileAsync(long companyId, long userId, BillingProfileInsertInfo info);

    /// <summary>Cobranças da empresa, mais recentes primeiro, no máximo 50 (US4, FR-017/FR-018).</summary>
    Task<List<PaymentInfo>> ListPaymentsAsync(long companyId, long userId);

    /// <summary>Cobrança com instruções de PIX/boleto (aberta); reconcilia com o provedor antes (R-05).</summary>
    Task<PaymentDetailInfo> GetPaymentAsync(long companyId, long userId, long paymentId);

    /// <summary>Cancela a tentativa de troca pendente (idempotente); outros tipos → 422.</summary>
    Task CancelPaymentAsync(long companyId, long userId, long paymentId);
}
