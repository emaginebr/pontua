using Microsoft.Extensions.Logging;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.DTO.Billing;
using Pontua.DTO.Payments;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>
/// Cartão salvo por empresa (008, research R-10; skill de pagamentos › fluxos §5). Divergência da skill: o dono é a
/// empresa (pagador da 005), não o usuário.
/// <list type="bullet">
/// <item>Salvar: tokeniza antes de cobrar (com o cliente atual), cobra com o token e grava o token cifrado só quando a
/// cobrança é aceita (aprovada ou em análise). Falha de tokenização ou de gravação não bloqueia a compra
/// (<c>cardSaved = false</c>).</item>
/// <item>Usar: confere o cliente do cartão com o atual e decifra só na requisição; divergente ou ilegível → apaga e 400
/// <c>saved_card_unavailable</c>. Recusa mantém o cartão.</item>
/// <item>Apagar: pelo responsável, na troca do CPF/CNPJ e quando a cobrança que salvou termina sem pagamento (se o cartão
/// ainda for o dela). Remover não altera a assinatura.</item>
/// </list>
/// Logs só com ids internos, nunca token, número ou dados do titular.
/// </summary>
public class SavedCardService : ISavedCardService
{
    public const string REMOVED_MESSAGE = "Cartão removido.";

    private readonly IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent, CompanySavedCard, PaymentReconciliationRun> _billingRepository;
    private readonly IPaymentGatewayAppService _paymentGateway;
    private readonly ISecretProtector? _protector;
    private readonly ICompanyAccessPolicy _accessPolicy;
    private readonly ICompanyRepository<Company> _companyRepository;
    private readonly ICompanyClock _companyClock;
    private readonly IClock _clock;
    private readonly ILogger<SavedCardService> _logger;

    /// <param name="protector">Nulo sem <c>Security:SecretEncryptionKey</c> (registrado só com a chave): recurso desligado.</param>
    public SavedCardService(
        IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent, CompanySavedCard, PaymentReconciliationRun> billingRepository,
        IPaymentGatewayAppService paymentGateway,
        ICompanyAccessPolicy accessPolicy,
        ICompanyRepository<Company> companyRepository,
        ICompanyClock companyClock,
        IClock clock,
        ILogger<SavedCardService> logger,
        ISecretProtector? protector = null)
    {
        _billingRepository = billingRepository;
        _paymentGateway = paymentGateway;
        _accessPolicy = accessPolicy;
        _companyRepository = companyRepository;
        _companyClock = companyClock;
        _clock = clock;
        _logger = logger;
        _protector = protector;
    }

    public bool IsEnabled => _protector != null;

    // ---------- Consulta e remoção pelo responsável ----------

    public async Task<SavedCardInfo?> GetAsync(long companyId, long userId)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        var company = await _companyRepository.GetByIdAsync(companyId)
                      ?? throw new NotFoundException(AccessContext.COMPANY_NOT_FOUND_MESSAGE);
        return await GetInfoAsync(companyId, company.TimeZone);
    }

    public async Task RemoveAsync(long companyId, long userId)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        if (await _billingRepository.DeleteSavedCardAsync(companyId))
            _logger.LogInformation("Cartão salvo da empresa {CompanyId} removido pelo usuário {UserId}.", companyId, userId);
    }

    public async Task<SavedCardInfo?> GetInfoAsync(long companyId, string timeZone)
    {
        var saved = await _billingRepository.GetSavedCardAsync(companyId);
        return saved == null
            ? null
            : new SavedCardInfo
            {
                Brand = saved.Brand,
                Last4 = saved.Last4,
                SavedAt = _companyClock.LocalDate(saved.UpdatedAt, timeZone)
            };
    }

    // ---------- Cobrança ----------

    public async Task<PreparedCard> PrepareAsync(long companyId, PaymentInsertInfo info, CompanyBillingProfile profile,
        string? customerId, string remoteIp)
    {
        if (info.UseSavedCard)
            return await PrepareSavedAsync(companyId, customerId, remoteIp);

        var typed = PaymentMapper.ToGatewayCard(info, profile, remoteIp);
        if (!info.SaveCard || !IsEnabled)
            // Sem pedido para salvar, ou recurso desligado (saveCard ignorado → cardSaved = null).
            return new PreparedCard { Card = typed, CustomerId = customerId };

        if (string.IsNullOrWhiteSpace(customerId) || string.IsNullOrWhiteSpace(remoteIp))
        {
            _logger.LogWarning("Cartão da empresa {CompanyId} não salvo: sem cliente no provedor ou sem IP do comprador.", companyId);
            return new PreparedCard { Card = typed, CustomerId = customerId, CardSaved = false };
        }

        try
        {
            var token = await _paymentGateway.TokenizeCardAsync(new GatewayTokenizeRequest
            {
                CustomerId = customerId,
                CreditCard = typed.CreditCard!,
                Holder = typed.Holder!,
                RemoteIp = remoteIp
            });
            if (string.IsNullOrWhiteSpace(token.Token))
                throw new PaymentGatewayFailureException(PaymentGatewayFailureKind.Unavailable, "Tokenização sem token.");

            // Cobra com o token (fluxos §5): o cartão digitado não segue adiante.
            return new PreparedCard
            {
                Card = new GatewayCardPayment { Token = token.Token, RemoteIp = remoteIp },
                NewToken = token,
                CustomerId = customerId,
                Brand = token.CardBrand ?? PaymentCardRules.DetectBrand(typed.CreditCard!.Number),
                Last4 = token.CardLast4 ?? PaymentCardRules.Last4(typed.CreditCard!.Number)
            };
        }
        catch (PaymentGatewayFailureException ex)
        {
            // A tokenização pode depender de liberação na conta: a compra segue com o cartão digitado.
            _logger.LogWarning("Tokenização do cartão da empresa {CompanyId} falhou ({Kind}); a compra segue sem salvar.",
                companyId, ex.Kind);
            return new PreparedCard { Card = typed, CustomerId = customerId, CardSaved = false };
        }
    }

    private async Task<PreparedCard> PrepareSavedAsync(long companyId, string? customerId, string remoteIp)
    {
        var saved = await _billingRepository.GetSavedCardAsync(companyId);
        if (saved == null || _protector == null)
            throw new SavedCardUnavailableException();

        // O token só vale com o cliente que o gerou (troca de CPF/CNPJ = outro cliente).
        if (string.IsNullOrEmpty(customerId) || !string.Equals(saved.ProviderCustomerId, customerId, StringComparison.Ordinal))
        {
            await _billingRepository.DeleteSavedCardAsync(companyId);
            _logger.LogWarning("Cartão salvo da empresa {CompanyId} era de outro cadastro de pagador: apagado.", companyId);
            throw new SavedCardUnavailableException(otherPayer: true);
        }

        if (!_protector.TryUnprotect(saved.TokenEncrypted, out var token) || string.IsNullOrWhiteSpace(token))
        {
            await _billingRepository.DeleteSavedCardAsync(companyId);
            _logger.LogWarning("Cartão salvo da empresa {CompanyId} ilegível (chave trocada ou dado adulterado): apagado.", companyId);
            throw new SavedCardUnavailableException();
        }

        return new PreparedCard
        {
            Card = new GatewayCardPayment { Token = token, RemoteIp = remoteIp },
            UsesSavedCard = true,
            CustomerId = customerId,
            Brand = saved.Brand,
            Last4 = saved.Last4
        };
    }

    public async Task<bool?> SaveAsync(long companyId, long? userId, PreparedCard card, long? sourcePaymentId)
    {
        if (!card.SaveRequested || _protector == null)
            return card.CardSaved;

        var token = card.NewToken!;
        var brand = (token.CardBrand ?? card.Brand ?? string.Empty).Trim().ToUpperInvariant();
        var last4 = (token.CardLast4 ?? card.Last4 ?? string.Empty).Trim();
        if (last4.Length != 4 || string.IsNullOrEmpty(card.CustomerId))
        {
            _logger.LogWarning("Cartão da empresa {CompanyId} não salvo: provedor sem bandeira/final ou sem cliente.", companyId);
            return false;
        }

        try
        {
            var now = _clock.UtcNow;
            await _billingRepository.UpsertSavedCardAsync(new CompanySavedCard
            {
                CompanyId = companyId,
                ProviderCustomerId = card.CustomerId,
                TokenEncrypted = _protector.Protect(token.Token),
                Brand = brand.Length == 0 ? "CARTAO" : brand,
                Last4 = last4,
                SavedByUserId = userId,
                SourcePaymentId = sourcePaymentId,
                CreatedAt = now,
                UpdatedAt = now
            });

            if (sourcePaymentId != null && await _billingRepository.GetPaymentAsync(sourcePaymentId.Value) is { } payment)
            {
                payment.SavedCardOnPayment = true;
                payment.UpdatedAt = now;
                await _billingRepository.UpdatePaymentAsync(payment);
            }

            _logger.LogInformation("Cartão salvo da empresa {CompanyId} gravado (cobrança {PaymentId}, usuário {UserId}).",
                companyId, sourcePaymentId, userId);
            return true;
        }
        catch (Exception ex)
        {
            // A compra já foi feita: só o cartão não fica salvo. Só o tipo no log (a mensagem pode trazer dados).
            _logger.LogWarning("Cartão da empresa {CompanyId} não salvo depois da cobrança ({ExceptionType}).", companyId, ex.GetType().Name);
            return false;
        }
    }

    // ---------- Remoção automática ----------

    public async Task<bool> ForgetIfSavedByAsync(Payment payment)
    {
        if (!payment.SavedCardOnPayment)
            return false;
        var saved = await _billingRepository.GetSavedCardAsync(payment.CompanyId);
        // Só se o cartão ainda for o que esta cobrança salvou (não um salvo depois por outra compra).
        if (saved == null || saved.SourcePaymentId != payment.PaymentId
            || (!string.IsNullOrEmpty(payment.CardLast4) && saved.Last4 != payment.CardLast4)
            || (!string.IsNullOrEmpty(payment.CardBrand) && !string.Equals(saved.Brand, payment.CardBrand, StringComparison.OrdinalIgnoreCase)))
            return false;

        await _billingRepository.DeleteSavedCardAsync(payment.CompanyId);
        _logger.LogInformation("Cartão salvo da empresa {CompanyId} apagado: a cobrança {PaymentId} que o salvou terminou sem pagamento.",
            payment.CompanyId, payment.PaymentId);
        return true;
    }

    public async Task<bool> ForgetAsync(long companyId)
    {
        var removed = await _billingRepository.DeleteSavedCardAsync(companyId);
        if (removed)
            _logger.LogInformation("Cartão salvo da empresa {CompanyId} apagado: o CPF/CNPJ do pagador mudou.", companyId);
        return removed;
    }
}
