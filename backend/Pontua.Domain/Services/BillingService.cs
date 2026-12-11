using FluentValidation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Validators;
using Pontua.DTO.Billing;
using Pontua.DTO.Settings;
using Pontua.DTO.Payments;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>
/// Dados de cobrança da empresa e cobranças (005, US1): só o responsável (FR-018). CPF/CNPJ só com dígitos no banco,
/// mascarado na resposta e nunca em log (FR-024). O cliente no provedor é criado na 1ª cobrança
/// (<see cref="SubscriptionService"/>) e atualizado aqui quando o perfil muda (R-07).
/// <para>
/// 008: pagar a renovação pendente/vencida pelo próprio Pontua (cartão na cobrança existente → ponto único
/// <see cref="IPaymentEventService.ApplyAsync"/>; PIX/boleto → as instruções da própria cobrança) e o PDF do boleto por
/// proxy (relido no provedor a cada download, sem URL externa). Dados de cartão só na requisição.
/// </para>
/// </summary>
public class BillingService : IBillingService
{
    public const string PROFILE_NOT_FOUND_MESSAGE = "Os dados de cobrança ainda não foram informados.";
    public const string PAYMENT_NOT_FOUND_MESSAGE = "Cobrança não encontrada.";
    public const string ONLY_CHANGE_ATTEMPT_MESSAGE = "Só a tentativa de troca de plano aguardando pagamento pode ser cancelada.";
    public const string ALREADY_PAID_MESSAGE = "Esta cobrança já foi paga e não pode ser cancelada.";
    public const string CANCELED_BY_OWNER_REASON = "Cancelada pelo responsável.";
    public const string CONCURRENT_PROFILE_MESSAGE = "Os dados de cobrança foram alterados ao mesmo tempo. Tente de novo.";
    public const string BOLETO_NOT_FOUND_MESSAGE = "Boleto não encontrado.";

    private readonly IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent, CompanySavedCard, PaymentReconciliationRun> _billingRepository;
    private readonly ICompanyRepository<Company> _companyRepository;
    private readonly ICompanyAccessPolicy _accessPolicy;
    private readonly ISubscriptionService _subscriptionService;
    private readonly IPaymentEventService _paymentEventService;
    private readonly IPaymentGatewayAppService _paymentGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICompanyClock _companyClock;
    private readonly IClock _clock;
    private readonly IValidator<BillingProfileInsertInfo> _profileValidator;
    private readonly IValidator<PaymentInsertInfo> _paymentValidator;
    private readonly IClientIpAccessor _clientIp;
    private readonly PaymentsSettings _paymentsSettings;
    private readonly ISavedCardService _savedCards;
    private readonly ILogger<BillingService> _logger;

    public BillingService(
        IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent, CompanySavedCard, PaymentReconciliationRun> billingRepository,
        ICompanyRepository<Company> companyRepository,
        ICompanyAccessPolicy accessPolicy,
        ISubscriptionService subscriptionService,
        IPaymentEventService paymentEventService,
        IPaymentGatewayAppService paymentGateway,
        IUnitOfWork unitOfWork,
        ICompanyClock companyClock,
        IClock clock,
        IValidator<BillingProfileInsertInfo> profileValidator,
        IValidator<PaymentInsertInfo> paymentValidator,
        IClientIpAccessor clientIp,
        IOptions<PaymentsSettings> paymentsSettings,
        ISavedCardService savedCards,
        ILogger<BillingService> logger)
    {
        _billingRepository = billingRepository;
        _companyRepository = companyRepository;
        _accessPolicy = accessPolicy;
        _subscriptionService = subscriptionService;
        _paymentEventService = paymentEventService;
        _paymentGateway = paymentGateway;
        _unitOfWork = unitOfWork;
        _companyClock = companyClock;
        _clock = clock;
        _profileValidator = profileValidator;
        _paymentValidator = paymentValidator;
        _clientIp = clientIp;
        _paymentsSettings = paymentsSettings.Value;
        _savedCards = savedCards;
        _logger = logger;
    }

    // ---------- Dados de cobrança ----------

    public async Task<BillingProfileInfo> GetProfileAsync(long companyId, long userId)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        var company = await RequireCompanyAsync(companyId);
        var profile = await _billingRepository.GetProfileAsync(companyId) ?? throw new NotFoundException(PROFILE_NOT_FOUND_MESSAGE);
        return ToInfo(profile, company.TimeZone);
    }

    public async Task<BillingProfileInfo> SaveProfileAsync(long companyId, long userId, BillingProfileInsertInfo info)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        await _profileValidator.EnsureValidAsync(info);
        var company = await RequireCompanyAsync(companyId);

        var now = _clock.UtcNow;
        var name = info.Name!.Trim();
        var email = info.Email!.Trim();
        var document = BillingDocuments.OnlyDigits(info.CpfCnpj);
        var profile = await _billingRepository.GetProfileAsync(companyId);

        if (profile == null)
        {
            // Contrato: cpfCnpj só é opcional quando o perfil já existe.
            if (document.Length == 0)
                throw new Exceptions.ValidationException("cpfCnpj", BillingProfileInsertInfoValidator.CPF_CNPJ_REQUIRED_MESSAGE);
            try
            {
                profile = await _billingRepository.InsertProfileAsync(new CompanyBillingProfile
                {
                    CompanyId = companyId,
                    Name = name,
                    CpfCnpj = document,
                    Email = email,
                    UpdatedByUserId = userId,
                    CreatedAt = now,
                    UpdatedAt = now
                });
            }
            catch (UniqueConstraintViolationException)
            {
                throw new ConflictException(CONCURRENT_PROFILE_MESSAGE);
            }

            _logger.LogInformation("Dados de cobrança da empresa {CompanyId} criados pelo usuário {UserId}.", companyId, userId);
            return ToInfo(profile, company.TimeZone);
        }

        profile.Name = name;
        profile.Email = email;
        var documentChanged = document.Length > 0 && document != profile.CpfCnpj;
        if (document.Length > 0)
            profile.CpfCnpj = document; // vazio mantém o documento atual

        var savedCardRemoved = false;
        if (documentChanged)
        {
            // R-10: outro CPF/CNPJ = outro pagador. O cliente antigo e o cartão salvo (token do cliente antigo) deixam de
            // valer; o cliente novo nasce na próxima cobrança, já com as notificações do provedor desligadas (R-06).
            profile.ProviderCustomerId = null;
            profile.ProviderNotificationsDisabledAt = null;
            savedCardRemoved = await _savedCards.ForgetAsync(companyId);
        }
        else if (!string.IsNullOrEmpty(profile.ProviderCustomerId) && _paymentGateway.Mode != GatewayCodes.MODE_DISABLED)
        {
            // Cliente já criado no provedor: atualiza junto (400 do provedor → payer_invalid; fora do ar → 503). Pagamento
            // desligado → só no Pontua (R-07); a próxima cobrança atualiza o cliente.
            profile.ProviderCustomerId = await GatewayErrors.CallAsync(() => _paymentGateway.EnsureCustomerAsync(ToCustomerRequest(profile)));
        }

        profile.UpdatedByUserId = userId;
        profile.UpdatedAt = now;
        await _billingRepository.UpdateProfileAsync(profile);
        _logger.LogInformation("Dados de cobrança da empresa {CompanyId} atualizados pelo usuário {UserId} (documento trocado: {DocumentChanged}).",
            companyId, userId, documentChanged);
        var updated = ToInfo(profile, company.TimeZone);
        updated.SavedCardRemoved = savedCardRemoved;
        return updated;
    }

    // ---------- Cobranças ----------

    public const int PAYMENTS_LIMIT = 50;

    public async Task<List<PaymentInfo>> ListPaymentsAsync(long companyId, long userId)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        var company = await RequireCompanyAsync(companyId);
        var payments = await _billingRepository.ListPaymentsAsync(companyId, PAYMENTS_LIMIT);
        return payments
            .OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.PaymentId)
            .Select(p => PaymentMapper.ToInfo(p, _companyClock, company.TimeZone))
            .ToList();
    }

    public async Task<PaymentDetailInfo> GetPaymentAsync(long companyId, long userId, long paymentId)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        var company = await RequireCompanyAsync(companyId);
        var payment = await RequirePaymentAsync(companyId, paymentId);

        // R-05: a consulta da tela (polling a cada 3 s) relê no provedor pelo ponto único, no máximo uma vez a cada
        // Payments:PollingMinIntervalSeconds (30 s).
        if (payment.NeedsSync(_clock.UtcNow, _paymentEventService.SyncInterval))
        {
            await _paymentEventService.ReconcileAsync(payment);
            payment = await RequirePaymentAsync(companyId, paymentId);
        }

        return await PaymentMapper.ToDetailWithInstructionsAsync(payment, _companyClock, company.TimeZone, _paymentGateway, _logger, _paymentsSettings.PixExpirationHours);
    }

    public async Task<PaymentCheckoutResult> PayAsync(long companyId, long userId, long paymentId, PaymentInsertInfo info)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        // R-07: pagamento desligado → 503 antes de qualquer leitura no provedor.
        if (_paymentGateway.Mode == GatewayCodes.MODE_DISABLED)
            throw new PaymentUnavailableException();
        await _paymentValidator.EnsureValidAsync(info);
        var company = await RequireCompanyAsync(companyId);
        var payment = await RequirePaymentAsync(companyId, paymentId);
        // Só renovação pendente/vencida com cobrança no provedor; a tentativa de troca se paga por ela mesma.
        if (!PaymentMapper.CanPay(payment) || !IsRealProviderId(payment.ProviderPaymentId))
            throw new PaymentNotPayableException();

        if (!info.IsCreditCard)
        {
            // PIX/boleto: as instruções da própria cobrança (o meio dela não muda aqui).
            return new PaymentCheckoutResult
            {
                Result = Pontua.DTO.Plans.PlanCodes.RESULT_PENDING,
                Payment = await PaymentMapper.ToDetailWithInstructionsAsync(payment, _companyClock, company.TimeZone, _paymentGateway, _logger, _paymentsSettings.PixExpirationHours),
                Overview = await _subscriptionService.GetOverviewAsync(companyId, userId)
            };
        }

        var profile = await _billingRepository.GetProfileAsync(companyId) ?? throw new BillingProfileRequiredException();
        // R-10: cartão salvo (decifrado só aqui) ou "salvar este" (tokeniza com o cliente da empresa antes de cobrar).
        var customerId = info.UseSavedCard || info.SaveCard ? await _subscriptionService.EnsureCustomerAsync(companyId) : null;
        var prepared = await _savedCards.PrepareAsync(companyId, info, profile, customerId, _clientIp.GetRemoteIp() ?? string.Empty);

        // Fora de transação (nunca com a trava): paga a cobrança existente — a assinatura continua a mesma (R-01).
        var result = await GatewayErrors.CallAsync(() => _paymentGateway.PayWithCardAsync(payment.ProviderPaymentId!, prepared.Card));
        if (result.Outcome == GatewayCardOutcome.Invalid)
            throw new CardInvalidException();
        if (result.Outcome == GatewayCardOutcome.Refused)
        {
            _logger.LogInformation("Cartão recusado ao pagar a renovação {PaymentId} da empresa {CompanyId}.", paymentId, companyId);
            // Recusa com o cartão salvo: ele continua salvo (R-10).
            throw new PaymentRefusedException(PaymentMapper.ToDetail(payment, _companyClock, company.TimeZone), prepared.UsesSavedCard);
        }

        await RecordCardAsync(companyId, paymentId, result, prepared);
        var cardSaved = await _savedCards.SaveAsync(companyId, userId, prepared, paymentId);
        if (result.Outcome == GatewayCardOutcome.Approved)
            await _paymentEventService.ApplyAsync(payment.ProviderPaymentId!, payment.ProviderSubscriptionId);

        payment = await RequirePaymentAsync(companyId, paymentId);
        _logger.LogInformation("Renovação {PaymentId} da empresa {CompanyId} paga com cartão pelo usuário {UserId}: {Status}.",
            paymentId, companyId, userId, payment.Status);
        return new PaymentCheckoutResult
        {
            Result = payment.Status == PaymentStatus.Confirmed ? Pontua.DTO.Plans.PlanCodes.RESULT_APPLIED : Pontua.DTO.Plans.PlanCodes.RESULT_PENDING,
            Payment = PaymentMapper.ToDetail(payment, _companyClock, company.TimeZone),
            Overview = await _subscriptionService.GetOverviewAsync(companyId, userId),
            CardSaved = cardSaved,
            CardSavedMessage = SubscriptionService.CardSavedMessage(cardSaved)
        };
    }

    /// <summary>Grava a forma (cartão), a bandeira e o final na renovação paga (transação curta com a assinatura travada).</summary>
    private async Task RecordCardAsync(long companyId, long paymentId, GatewayCardResult result, PreparedCard prepared)
    {
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            await _subscriptionService.LockCurrentAsync(companyId);
            var payment = await RequirePaymentAsync(companyId, paymentId);
            payment.Method = PaymentMethod.CreditCard;
            payment.CardBrand = result.CardBrand ?? result.Payment?.CardBrand ?? prepared.Brand ?? payment.CardBrand;
            payment.CardLast4 = result.CardLast4 ?? result.Payment?.CardLast4 ?? prepared.Last4 ?? payment.CardLast4;
            payment.PaidWithSavedCard = prepared.UsesSavedCard;
            payment.UpdatedAt = _clock.UtcNow;
            await _billingRepository.UpdatePaymentAsync(payment);
            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }
    }

    public async Task<byte[]> GetBoletoPdfAsync(long companyId, long userId, long paymentId)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        var payment = await RequirePaymentAsync(companyId, paymentId);
        // Só boleto em aberto com cobrança no provedor; o resto é 404 (sem dizer por quê).
        if (payment.Method != PaymentMethod.Boleto || !payment.IsOpen || !IsRealProviderId(payment.ProviderPaymentId))
            throw new NotFoundException(BOLETO_NOT_FOUND_MESSAGE);

        var pdf = await GatewayErrors.CallAsync(() => _paymentGateway.GetBankSlipPdfAsync(payment.ProviderPaymentId!));
        if (pdf == null || pdf.Length == 0)
            throw new NotFoundException(BOLETO_NOT_FOUND_MESSAGE);
        return pdf;
    }

    private static bool IsRealProviderId(string? id) =>
        !string.IsNullOrEmpty(id) && !id.StartsWith("sim-", StringComparison.Ordinal);

    public async Task CancelPaymentAsync(long companyId, long userId, long paymentId)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);

        string? toCancel = null;
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            await _subscriptionService.LockCurrentAsync(companyId);
            var payment = await RequirePaymentAsync(companyId, paymentId);
            if (!payment.IsChangeAttempt)
                throw new BusinessRuleException(ONLY_CHANGE_ATTEMPT_MESSAGE);
            if (payment.Status is PaymentStatus.Confirmed or PaymentStatus.Refunded)
                throw new BusinessRuleException(ALREADY_PAID_MESSAGE);

            if (payment.IsOpen)
            {
                var now = _clock.UtcNow;
                payment.Status = PaymentStatus.Canceled;
                payment.CanceledAt = now;
                payment.FailureReason = CANCELED_BY_OWNER_REASON;
                payment.UpdatedAt = now;
                await _billingRepository.UpdatePaymentAsync(payment);
                await _savedCards.ForgetIfSavedByAsync(payment); // R-10: a cobrança que salvou terminou sem pagamento
                toCancel = payment.ProviderSubscriptionId;
                _logger.LogInformation("Tentativa de troca {PaymentId} da empresa {CompanyId} cancelada pelo usuário {UserId}.",
                    paymentId, companyId, userId);
            }

            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }

        // Depois do commit (fora da trava); se falhar e a cobrança for paga mesmo assim, o webhook estorna (FR-016).
        // Desligado (R-07): não há como falar com o provedor; a assinatura órfã é resolvida pela reconciliação.
        if (!string.IsNullOrEmpty(toCancel) && _paymentGateway.Mode != GatewayCodes.MODE_DISABLED)
        {
            try
            {
                await _paymentGateway.CancelSubscriptionAsync(toCancel);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Falha ao cancelar a assinatura {SubscriptionId} no provedor de pagamento.", toCancel);
            }
        }
    }

    // ---------- Auxiliares ----------

    /// <summary>Pedido de cliente para a porta (CPF/CNPJ só dígitos; nunca logar).</summary>
    public static GatewayCustomerRequest ToCustomerRequest(CompanyBillingProfile profile) => new()
    {
        CompanyId = profile.CompanyId,
        ExistingCustomerId = profile.ProviderCustomerId,
        Name = profile.Name,
        CpfCnpj = profile.CpfCnpj,
        Email = profile.Email
    };

    private BillingProfileInfo ToInfo(CompanyBillingProfile profile, string timeZone) => new()
    {
        Name = profile.Name,
        CpfCnpjMasked = BillingDocuments.Mask(profile.CpfCnpj),
        PersonType = profile.IsCompany ? BillingProfileInfo.PERSON_COMPANY : BillingProfileInfo.PERSON_INDIVIDUAL,
        Email = profile.Email,
        UpdatedAt = _companyClock.LocalDate(profile.UpdatedAt, timeZone)
    };

    private async Task<Payment> RequirePaymentAsync(long companyId, long paymentId)
    {
        var payment = await _billingRepository.GetPaymentAsync(paymentId);
        if (payment == null || payment.CompanyId != companyId)
            throw new NotFoundException(PAYMENT_NOT_FOUND_MESSAGE);
        return payment;
    }

    private async Task<Company> RequireCompanyAsync(long companyId) =>
        await _companyRepository.GetByIdAsync(companyId)
        ?? throw new NotFoundException(AccessContext.COMPANY_NOT_FOUND_MESSAGE);
}
