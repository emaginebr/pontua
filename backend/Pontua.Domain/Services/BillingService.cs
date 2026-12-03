using FluentValidation;
using Microsoft.Extensions.Logging;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Validators;
using Pontua.DTO.Billing;
using Pontua.DTO.Payments;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>
/// Dados de cobrança da empresa e cobranças (005, US1): só o responsável (FR-018). CPF/CNPJ só com dígitos no banco,
/// mascarado na resposta e nunca em log (FR-024). O cliente no provedor é criado na 1ª cobrança
/// (<see cref="SubscriptionService"/>) e atualizado aqui quando o perfil muda (R-07).
/// </summary>
public class BillingService : IBillingService
{
    public const string PROFILE_NOT_FOUND_MESSAGE = "Os dados de cobrança ainda não foram informados.";
    public const string PAYMENT_NOT_FOUND_MESSAGE = "Cobrança não encontrada.";
    public const string ONLY_CHANGE_ATTEMPT_MESSAGE = "Só a tentativa de troca de plano aguardando pagamento pode ser cancelada.";
    public const string ALREADY_PAID_MESSAGE = "Esta cobrança já foi paga e não pode ser cancelada.";
    public const string CANCELED_BY_OWNER_REASON = "Cancelada pelo responsável.";
    public const string CONCURRENT_PROFILE_MESSAGE = "Os dados de cobrança foram alterados ao mesmo tempo. Tente de novo.";

    private readonly IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent> _billingRepository;
    private readonly ICompanyRepository<Company> _companyRepository;
    private readonly ICompanyAccessPolicy _accessPolicy;
    private readonly ISubscriptionService _subscriptionService;
    private readonly IPaymentEventService _paymentEventService;
    private readonly IPaymentGatewayAppService _paymentGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICompanyClock _companyClock;
    private readonly IClock _clock;
    private readonly IValidator<BillingProfileInsertInfo> _profileValidator;
    private readonly ILogger<BillingService> _logger;

    public BillingService(
        IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent> billingRepository,
        ICompanyRepository<Company> companyRepository,
        ICompanyAccessPolicy accessPolicy,
        ISubscriptionService subscriptionService,
        IPaymentEventService paymentEventService,
        IPaymentGatewayAppService paymentGateway,
        IUnitOfWork unitOfWork,
        ICompanyClock companyClock,
        IClock clock,
        IValidator<BillingProfileInsertInfo> profileValidator,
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
        if (document.Length > 0)
            profile.CpfCnpj = document; // vazio mantém o documento atual

        // Cliente já criado no provedor: atualiza junto (400 do provedor → erro no campo; fora do ar → 503).
        if (!string.IsNullOrEmpty(profile.AsaasCustomerId))
            profile.AsaasCustomerId = await GatewayErrors.CallAsync(() => _paymentGateway.EnsureCustomerAsync(ToCustomerRequest(profile)));

        profile.UpdatedByUserId = userId;
        profile.UpdatedAt = now;
        await _billingRepository.UpdateProfileAsync(profile);
        _logger.LogInformation("Dados de cobrança da empresa {CompanyId} atualizados pelo usuário {UserId}.", companyId, userId);
        return ToInfo(profile, company.TimeZone);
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

        // R-05: a consulta da tela (a cada 5 s) dispara a reconciliação (no máximo uma a cada 30 s).
        if (payment.NeedsSync(_clock.UtcNow, PaymentEventService.SYNC_INTERVAL))
        {
            await _paymentEventService.ReconcileAsync(payment);
            payment = await RequirePaymentAsync(companyId, paymentId);
        }

        var detail = PaymentMapper.ToDetail(payment, _companyClock, company.TimeZone);
        if (payment.IsOpen && payment.Method != PaymentMethod.CreditCard && !string.IsNullOrEmpty(payment.ProviderPaymentId))
            await FillInstructionsAsync(detail, payment);
        return detail;
    }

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
        if (!string.IsNullOrEmpty(toCancel))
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
        ExistingCustomerId = profile.AsaasCustomerId,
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

    private async Task FillInstructionsAsync(PaymentDetailInfo detail, Payment payment)
    {
        try
        {
            var instructions = await _paymentGateway.GetPaymentInstructionsAsync(payment.ProviderPaymentId!, PaymentMapper.CodeOf(payment.Method));
            if (payment.Method == PaymentMethod.Pix && instructions.Pix != null)
                detail.Pix = new PixInstructionsInfo
                {
                    Payload = instructions.Pix.Payload,
                    QrCodeImage = instructions.Pix.QrCodeImage,
                    ExpiresAt = instructions.Pix.ExpiresAt
                };
            if (payment.Method == PaymentMethod.Boleto && instructions.Boleto != null)
                detail.Boleto = new BoletoInstructionsInfo
                {
                    IdentificationField = instructions.Boleto.IdentificationField,
                    BankSlipUrl = instructions.Boleto.BankSlipUrl ?? payment.BankSlipUrl
                };
        }
        catch (PaymentGatewayFailureException ex)
        {
            // A fatura (invoiceUrl) continua disponível; o app tenta de novo na próxima consulta.
            _logger.LogWarning("Instruções da cobrança {PaymentId} indisponíveis no provedor ({Kind}).", payment.PaymentId, ex.Kind);
        }
    }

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
