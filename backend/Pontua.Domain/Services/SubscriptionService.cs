using FluentValidation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Validators;
using Pontua.DTO.Billing;
using Pontua.DTO.Payments;
using Pontua.DTO.Plans;
using Pontua.DTO.Settings;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>
/// Assinatura da empresa (004): catálogo e uso (R-01/R-06), troca de plano pelo responsável (FR-014 a FR-019),
/// virada de período preguiçosa sem job (R-03) e histórico (FR-004). Toda alteração roda numa transação com a linha de
/// <c>company_subscriptions</c> travada (R-04); a cobrança passa por <see cref="IPaymentGatewayAppService"/> (R-08).
/// <para>
/// 005 (R-02/R-03): com o provedor real, a troca imediata cria uma assinatura no provedor <b>fora</b> da
/// transação, grava a cobrança <c>Pending</c> numa transação curta e o plano só muda na confirmação
/// (<see cref="ActivateChangeAsync"/>, chamado também pelo <see cref="PaymentEventService"/>); falha ao gravar depois de
/// criar no provedor cancela a assinatura criada (compensação). Com o simulado, o fluxo da 004 continua numa transação
/// só (o simulado não faz rede e confirma ou recusa na hora).
/// </para>
/// <para>
/// 008 (R-01/R-04/R-11): cartão digitado no Pontua e enviado na criação da assinatura (1ª cobrança capturada na hora):
/// grava a tentativa <c>Pending</c> antes (trava + índice único), chama o provedor fora da trava e, aprovado, aplica pelo
/// ponto único (<see cref="IPaymentEventService.ApplyAsync"/>, que relê no provedor e confere o valor). Toda aplicação de
/// plano por pagamento marca <c>applied_at</c> atomicamente (<see cref="ActivateChangeAsync"/>/<see cref="ApplyRenewalAsync"/>).
/// Mesma tentativa já pendente → 409 <c>payment_pending</c>. Nada de dados de cartão em log, banco ou resposta.
/// </para>
/// </summary>
public partial class SubscriptionService : ISubscriptionService
{
    public const int HISTORY_LIMIT = 50;

    /// <summary>Salvaguarda do laço da virada de período (um passo por período vencido).</summary>
    public const int MAX_PERIOD_STEPS = 1200;

    public const string SAME_PLAN_MESSAGE = "Este já é o seu plano.";
    public const string PAYMENT_DECLINED_MESSAGE = "Pagamento não aprovado. Tente novamente.";
    public const string PAYMENT_METHOD_REQUIRED_MESSAGE = "Informe o meio de pagamento: pix, boleto ou creditCard.";
    public const string PLAN_CHANGED_MESSAGE = "O plano da empresa mudou enquanto a cobrança era criada. Tente de novo.";
    public const string REPLACED_REASON = "Substituída por uma nova escolha de plano.";

    /// <summary>008: motivos fixos das tentativas com cartão encerradas sem cobrança (nunca a mensagem do provedor).</summary>
    public const string CARD_REFUSED_REASON = "Cartão recusado.";
    public const string CARD_INVALID_REASON = "Dados do cartão não aceitos.";
    public const string PAYMENT_UNAVAILABLE_REASON = "Pagamento indisponível no momento da tentativa.";

    private readonly ISubscriptionRepository<CompanySubscription, PlanChange> _subscriptionRepository;
    private readonly ICompanyRepository<Company> _companyRepository;
    private readonly IUserRepository<User> _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICompanyAccessPolicy _accessPolicy;
    private readonly ICompanyClock _companyClock;
    private readonly IClock _clock;
    private readonly IPaymentGatewayAppService _paymentGateway;
    private readonly IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent, CompanySavedCard, PaymentReconciliationRun> _billingRepository;
    private readonly IValidator<PlanChangeInsertInfo> _changeValidator;
    private readonly IEmailOutbox _emailOutbox;
    private readonly IValidator<PaymentInsertInfo> _paymentValidator;
    private readonly IClientIpAccessor _clientIp;
    private readonly Func<IPaymentEventService> _paymentEvents;
    private readonly PaymentsSettings _paymentsSettings;
    private readonly ISavedCardService _savedCards;
    private readonly IPaymentEmails _paymentEmails;
    private readonly ILogger<SubscriptionService> _logger;

    public SubscriptionService(
        ISubscriptionRepository<CompanySubscription, PlanChange> subscriptionRepository,
        ICompanyRepository<Company> companyRepository,
        IUserRepository<User> userRepository,
        IUnitOfWork unitOfWork,
        ICompanyAccessPolicy accessPolicy,
        ICompanyClock companyClock,
        IClock clock,
        IPaymentGatewayAppService paymentGateway,
        IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent, CompanySavedCard, PaymentReconciliationRun> billingRepository,
        IValidator<PlanChangeInsertInfo> changeValidator,
        IEmailOutbox emailOutbox,
        IValidator<PaymentInsertInfo> paymentValidator,
        IClientIpAccessor clientIp,
        Func<IPaymentEventService> paymentEvents,
        IOptions<PaymentsSettings> paymentsSettings,
        ISavedCardService savedCards,
        IPaymentEmails paymentEmails,
        ILogger<SubscriptionService> logger)
    {
        _subscriptionRepository = subscriptionRepository;
        _companyRepository = companyRepository;
        _userRepository = userRepository;
        _unitOfWork = unitOfWork;
        _accessPolicy = accessPolicy;
        _companyClock = companyClock;
        _clock = clock;
        _paymentGateway = paymentGateway;
        _billingRepository = billingRepository;
        _changeValidator = changeValidator;
        _emailOutbox = emailOutbox;
        _paymentValidator = paymentValidator;
        _clientIp = clientIp;
        // Fábrica (e não a dependência direta): o PaymentEventService depende deste serviço (ciclo).
        _paymentEvents = paymentEvents;
        _paymentsSettings = paymentsSettings.Value;
        _savedCards = savedCards;
        _paymentEmails = paymentEmails;
        _logger = logger;
    }

    // ---------- Assinatura e virada de período ----------

    public async Task<CompanySubscription> CreateFreeAsync(long companyId, DateTime utcNow, long? userId = null)
    {
        var subscription = new CompanySubscription
        {
            CompanyId = companyId,
            Plan = PlanCode.Free,
            BillingPeriod = null,
            CurrentPeriodStart = utcNow,
            CurrentPeriodEnd = null,
            CreatedAt = utcNow,
            UpdatedAt = utcNow
        };
        subscription = await _subscriptionRepository.InsertAsync(subscription);
        await _subscriptionRepository.InsertChangeAsync(new PlanChange
        {
            CompanyId = companyId,
            Kind = PlanChangeKind.Initial,
            ToPlan = PlanCode.Free,
            AmountCents = 0,
            PaymentResult = PaymentResult.NotApplicable,
            ChangedByUserId = userId,
            CreatedAt = utcNow
        });
        return subscription;
    }

    public async Task<CompanySubscription> LockCurrentAsync(long companyId)
    {
        var now = _clock.UtcNow;
        var subscription = await _subscriptionRepository.GetForUpdateAsync(companyId);
        if (subscription == null)
        {
            _logger.LogWarning("Empresa {CompanyId} sem assinatura: criando a assinatura Grátis.", companyId);
            return await CreateFreeAsync(companyId, now);
        }

        await EnsureCurrentAsync(subscription, now);
        return subscription;
    }

    public async Task<bool> EnsureCurrentAsync(CompanySubscription subscription, DateTime utcNow)
    {
        // Bloqueada: a vigência vencida fica parada até pagar a renovação ou ir para o Grátis (R-06).
        var steps = 0;
        var changed = false;
        while (subscription.IsDue(utcNow) && !subscription.IsBlocked && steps++ < MAX_PERIOD_STEPS)
        {
            var advanced = IsSimulated
                ? await TurnOverSimulatedAsync(subscription)
                : await TurnOverWithProviderAsync(subscription, utcNow);
            if (!advanced)
                break;
            changed = true;
        }

        if (!changed)
            return false;

        subscription.UpdatedAt = utcNow;
        await _subscriptionRepository.UpdateAsync(subscription);
        _logger.LogInformation("Virada de período da empresa {CompanyId}: plano {Plan} até {PeriodEnd}{Blocked}.",
            subscription.CompanyId, subscription.Plan, subscription.CurrentPeriodEnd, subscription.IsBlocked ? " (bloqueada)" : "");
        return true;
    }

    /// <summary>
    /// Virada com o simulado (004, R-08): Grátis agendado sem cobrança; senão cobra na hora o período seguinte (o plano
    /// agendado, se pago). Recusado → a empresa fica bloqueada desde o fim da vigência (005, R-06: substitui o
    /// <c>FallBackAfterDeclineAsync</c> da 004).
    /// </summary>
    private async Task<bool> TurnOverSimulatedAsync(CompanySubscription subscription)
    {
        var end = subscription.CurrentPeriodEnd!.Value;
        if (subscription.ScheduledPlan == PlanCode.Free)
        {
            await ApplyScheduledFreeAsync(subscription, end);
            return true;
        }

        var payment = await ChargeSimulatedRenewalAsync(subscription, null, end);
        if (payment.Status == PaymentStatus.Declined)
        {
            await RecordDeclinedRenewalAsync(subscription, payment, end);
            await BlockAsync(subscription, payment.PaymentId, end);
            return true;
        }

        await ApplyRenewalAsync(subscription, payment, end);
        return true;
    }

    /// <summary>
    /// Virada com o provedor real (R-03, R-06): não cobra — a renovação vem da assinatura recorrente. Renovação já paga
    /// para esta vigência → aplica; Grátis agendado → aplica e cancela a assinatura e as renovações abertas no provedor
    /// (depois do commit); senão, passado o fim do dia seguinte ao vencimento sem confirmação → bloqueia (preguiçoso,
    /// cobre aviso perdido). Devolve se avançou.
    /// </summary>
    private async Task<bool> TurnOverWithProviderAsync(CompanySubscription subscription, DateTime utcNow)
    {
        var end = subscription.CurrentPeriodEnd!.Value;
        var prepaid = await _billingRepository.GetConfirmedRenewalStartingAtAsync(subscription.CompanyId, end);
        if (prepaid != null)
        {
            await ApplyRenewalAsync(subscription, prepaid, end);
            return true;
        }

        if (subscription.ScheduledPlan == PlanCode.Free)
        {
            await ApplyScheduledFreeAsync(subscription, end);
            return true;
        }

        var company = await RequireCompanyAsync(subscription.CompanyId);
        var deadline = BlockDeadline(end, company.TimeZone);
        if (utcNow < deadline)
            return false;

        var open = await _billingRepository.GetOpenRenewalAsync(subscription.CompanyId);
        if (!await BlockAsync(subscription, open?.PaymentId, deadline))
            return false;
        // R-06: bloqueio preguiçoso (aviso de vencimento perdido) → o mesmo aviso de vencida, uma vez por cobrança.
        if (open != null)
            await _paymentEmails.RenewalOverdueAsync(open);
        return true;
    }

    // ---------- Uso e limites ----------

    public async Task<PlanUsage> GetUsageAsync(long companyId, long? excludeInvitationId = null)
    {
        var members = await _subscriptionRepository.CountActiveMembersAsync(companyId);
        var reserved = await _subscriptionRepository.SumReservedSeatsAsync(companyId, _clock.UtcNow, excludeInvitationId);
        var teams = await _subscriptionRepository.CountActiveTeamsAsync(companyId);
        var positions = await _subscriptionRepository.CountActivePositionsAsync(companyId);
        return new PlanUsage(members, reserved, teams, positions);
    }

    public PlanLimits EffectiveLimits(CompanySubscription subscription) => PlanCatalog.EffectiveLimits(subscription);

    // ---------- Leituras ----------

    public async Task<CompanyPlanSummary> GetSummaryAsync(long companyId, bool isOwner = false)
    {
        var company = await RequireCompanyAsync(companyId);
        var subscription = await GetCurrentAsync(companyId);
        var usage = await GetUsageAsync(companyId);
        var plan = PlanCatalog.Get(subscription.Plan);
        var limits = EffectiveLimits(subscription);
        return new CompanyPlanSummary
        {
            Code = PlanCatalog.CodeOf(plan.Code),
            Name = plan.Name,
            BillingPeriod = PlanCatalog.CodeOf(subscription.BillingPeriod),
            Limits = ToLimitsInfo(limits),
            Usage = ToUsageInfo(usage),
            OverLimit = PlanCatalog.IsOverLimit(plan, usage),
            Blocked = subscription.IsBlocked,
            ScheduledChange = ToScheduledInfo(subscription, company.TimeZone),
            // Dados de cobrança só para o responsável (005); renovação fica de fora (já tem o bloqueio).
            PendingPayment = isOwner ? ToPendingSummary(await _billingRepository.GetOpenChangeAttemptAsync(companyId)) : null
        };
    }

    private static PendingPaymentSummaryInfo? ToPendingSummary(Payment? payment) =>
        payment == null || !payment.IsChangeAttempt || !payment.IsOpen
            ? null
            : new PendingPaymentSummaryInfo
            {
                Plan = PlanCatalog.CodeOf(payment.Plan),
                BillingPeriod = PlanCatalog.CodeOf(payment.BillingPeriod)!,
                Status = ApiText.Of(payment.Status)
            };

    public async Task<PlanOverview> GetOverviewAsync(long companyId, long userId)
    {
        var access = await _accessPolicy.RequireMemberAsync(companyId, userId);
        return await BuildOverviewAsync(companyId, access.IsOwner);
    }

    public async Task<List<PlanChangeInfo>> ListHistoryAsync(long companyId, long userId)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        var company = await RequireCompanyAsync(companyId);
        var changes = await _subscriptionRepository.ListChangesAsync(companyId, HISTORY_LIMIT);
        var userIds = changes.Where(c => c.ChangedByUserId != null).Select(c => c.ChangedByUserId!.Value).Distinct().ToList();
        var names = userIds.Count == 0
            ? new Dictionary<long, string>()
            : (await _userRepository.GetByIdsAsync(userIds)).ToDictionary(u => u.UserId, u => u.Name);

        return changes
            .OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.PlanChangeId)
            .Select(c => new PlanChangeInfo
            {
                Kind = ApiText.Of(c.Kind),
                FromPlan = c.FromPlan == null ? null : PlanCatalog.CodeOf(c.FromPlan.Value),
                FromBillingPeriod = PlanCatalog.CodeOf(c.FromBillingPeriod),
                ToPlan = PlanCatalog.CodeOf(c.ToPlan),
                ToBillingPeriod = PlanCatalog.CodeOf(c.ToBillingPeriod),
                AmountCents = c.AmountCents,
                PaymentResult = ApiText.Of(c.PaymentResult),
                ChangedBy = c.ChangedByUserId == null ? null : names.GetValueOrDefault(c.ChangedByUserId.Value),
                CreatedAt = c.CreatedAt,
                EffectiveAt = c.Kind == PlanChangeKind.DowngradeScheduled && c.EffectiveAt != null
                    ? _companyClock.LocalDate(c.EffectiveAt.Value, company.TimeZone)
                    : null
            })
            .ToList();
    }

    // ---------- Troca de plano ----------

    public async Task<PaymentCheckoutResult> ChangeAsync(long companyId, long userId, PlanChangeInsertInfo info)
    {
        // Acesso antes da validação: quem não é membro recebe 404 sem saber se o corpo era válido.
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        await _changeValidator.EnsureValidAsync(info);

        var target = PlanCatalog.ParsePlan(info.Plan)!.Value;
        var targetPeriod = target == PlanCode.Free ? null : PlanCatalog.ParseBillingPeriod(info.BillingPeriod);
        var payment = PaymentOf(info);

        return IsSimulated
            ? await ChangeInTransactionAsync(companyId, userId, target, targetPeriod, payment ?? new PaymentInsertInfo { Method = PaymentInsertInfo.METHOD_PIX })
            : await ChangeWithProviderAsync(companyId, userId, target, targetPeriod, payment);
    }

    /// <summary>
    /// Bloco de pagamento efetivo (008): <c>payment</c> ou, sem ele, o atalho <c>paymentMethod</c> da 005 (só o meio).
    /// Nulo = nenhum meio informado.
    /// </summary>
    private static PaymentInsertInfo? PaymentOf(PlanChangeInsertInfo info)
    {
        if (info.Payment != null)
        {
            if (string.IsNullOrWhiteSpace(info.Payment.Method))
                info.Payment.Method = info.PaymentMethod;
            return string.IsNullOrWhiteSpace(info.Payment.Method) ? null : info.Payment;
        }

        return string.IsNullOrWhiteSpace(info.PaymentMethod) ? null : new PaymentInsertInfo { Method = info.PaymentMethod.Trim() };
    }

    /// <summary>
    /// Valida o bloco de pagamento só quando a ação cobra (mensagens fixas, sem eco do valor); os campos ganham o prefixo
    /// do corpo (<c>payment.creditCard.number</c>).
    /// </summary>
    private async Task ValidatePaymentAsync(PaymentInsertInfo payment, string? prefix)
    {
        try
        {
            await _paymentValidator.EnsureValidAsync(payment);
        }
        catch (Exceptions.ValidationException ex) when (!string.IsNullOrEmpty(prefix))
        {
            throw new Exceptions.ValidationException(ex.Message, ex.Errors.Select(e => new FieldError($"{prefix}.{e.Field}", e.Message)));
        }
    }

    /// <summary>
    /// Fluxo da 004 numa transação só: agendamento (qualquer provedor) e troca imediata com o simulado (sem rede).
    /// Com o provedor real, a troca imediata nunca chama o provedor com a trava retida: se a corrida tornou a troca
    /// imediata, responde 409 para o app tentar de novo.
    /// </summary>
    private async Task<PaymentCheckoutResult> ChangeInTransactionAsync(
        long companyId, long userId, PlanCode target, BillingPeriod? targetPeriod, PaymentInsertInfo payment)
    {
        string result;
        Attempt? attempt = null;
        PreparedCard? prepared = null;
        var toCancel = new List<string>();
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var now = _clock.UtcNow;
            var subscription = await LockCurrentAsync(companyId);
            if (subscription.IsBlocked)
            {
                // R-06 / FR-013b: bloqueada só vai para o Grátis (imediato) ou paga a renovação (simulado: mesmo plano).
                (result, attempt) = await ChangeWhileBlockedAsync(subscription, target, targetPeriod, userId, now);
            }
            else if (EnsureNotSamePlan(subscription, target, targetPeriod) && IsImmediate(subscription, target, targetPeriod))
            {
                if (!IsSimulated)
                    throw new ConflictException(PLAN_CHANGED_MESSAGE);
                await ValidatePaymentAsync(payment, "payment");
                var method = PaymentMapper.ParseMethod(payment.Method) ?? PaymentMethod.Pix;
                var company = await RequireCompanyAsync(companyId);
                // R-03: crédito proporcional com a assinatura travada (o simulado não vai à rede).
                var quote = await QuoteAsync(subscription, target, targetPeriod!.Value);
                var request = BuildSubscriptionRequest(companyId, null, target, targetPeriod.Value, method, company.TimeZone,
                    quote.TotalAmountCents);
                if (method == PaymentMethod.CreditCard)
                {
                    // R-10: com cartão salvo ou "salvar este", o token é do cliente da empresa.
                    var customerId = payment.UseSavedCard || payment.SaveCard ? await EnsureCustomerAsync(companyId) : null;
                    prepared = await PrepareCardAsync(companyId, payment, customerId);
                    request.Card = prepared.Card;
                }

                var created = await GatewayErrors.CallAsync(() => _paymentGateway.CreateSubscriptionAsync(request));
                attempt = await RecordAttemptAsync(subscription, target, targetPeriod.Value, method, created, userId, now, toCancel,
                    quote, prepared);
                result = ResultOf(attempt.Payment);
            }
            else
            {
                await ScheduleAsync(subscription, target, targetPeriod, userId, now);
                result = PlanCodes.RESULT_SCHEDULED;
            }

            // A tentativa recusada também fica no histórico (data-model › plan_changes).
            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }

        await CancelAtProviderAsync(toCancel);
        if (attempt?.Declined == true)
            throw new PaymentRefusedException(await DetailAsync(companyId, attempt.Payment), prepared?.UsesSavedCard == true);
        var cardSaved = prepared == null || attempt == null
            ? null
            : await _savedCards.SaveAsync(companyId, userId, prepared, attempt.Payment.PaymentId);
        return await BuildChangeResultAsync(companyId, result, attempt?.Payment, cardSaved);
    }

    /// <summary>
    /// Troca com o provedor real (plan.md › Fluxos-chave): (1) sem trava: mesmo plano, agendamento ou dados de cobrança
    /// e cliente no provedor; cartão → <see cref="ChangeWithCardAsync"/>; PIX/boleto: (2) mesma tentativa já pendente →
    /// 409 <c>payment_pending</c> sem chamar o provedor (R-11); (3) fora de transação: cria a assinatura no provedor
    /// (falha → 503, nada gravado); (4) transação curta com trava: confere a troca, cancela a tentativa pendente diferente
    /// e grava a cobrança; falha → cancela a assinatura criada (compensação); (5) depois do commit: cancela no provedor as
    /// assinaturas substituídas.
    /// </summary>
    private async Task<PaymentCheckoutResult> ChangeWithProviderAsync(
        long companyId, long userId, PlanCode target, BillingPeriod? targetPeriod, PaymentInsertInfo? payment)
    {
        var method = PaymentMapper.ParseMethod(payment?.Method);
        var current = await GetCurrentAsync(companyId);
        var samePlan = current.Plan == target && current.BillingPeriod == targetPeriod;
        if (current.IsBlocked)
        {
            // FR-013b: Grátis imediato (sem provedor antes da transação; os cancelamentos vão depois do commit).
            if (target == PlanCode.Free)
                return await ChangeInTransactionAsync(companyId, userId, target, targetPeriod, new PaymentInsertInfo { Method = PaymentInsertInfo.METHOD_PIX });
            // R-10: paga herdada do simulado, bloqueada → "Pagar" cria a assinatura no plano vigente.
            if (samePlan && NeedsProviderSubscription(current))
                return await PayRenewalWithProviderAsync(companyId, userId, payment);
            throw new CompanyBlockedException(isOwner: true);
        }

        if (samePlan)
        {
            if (NeedsProviderSubscription(current) && InRenewalWindow(current, _clock.UtcNow))
                return await PayRenewalWithProviderAsync(companyId, userId, payment);
            throw new Exceptions.ValidationException("plan", SAME_PLAN_MESSAGE);
        }

        if (!IsImmediate(current, target, targetPeriod))
            return await ScheduleWithProviderAsync(companyId, userId, current, target, targetPeriod);

        // R-07: pagamento desligado → 503 antes de qualquer gravação ou chamada.
        EnsurePaymentsEnabled();
        if (method == null || payment == null)
            throw new Exceptions.ValidationException("paymentMethod", PAYMENT_METHOD_REQUIRED_MESSAGE);
        await ValidatePaymentAsync(payment, "payment");

        var company = await RequireCompanyAsync(companyId);
        var customerId = await EnsureCustomerAsync(companyId);
        if (method == PaymentMethod.CreditCard)
            return await ChangeWithCardAsync(companyId, userId, target, targetPeriod!.Value, payment, customerId, company);

        // R-11: a mesma tentativa PIX/boleto já pendente é devolvida (409), sem criar outra cobrança.
        var same = await FindSamePendingAttemptAsync(companyId, target, targetPeriod!.Value, method.Value);
        if (same != null)
            throw new PaymentPendingException(await DetailAsync(companyId, same));

        // R-03: o servidor sempre recalcula o crédito (nunca confia na prévia); a assinatura nasce com value = total.
        var quote = await QuoteAsync(current, target, targetPeriod.Value);
        var request = BuildSubscriptionRequest(companyId, customerId, target, targetPeriod.Value, method.Value, company.TimeZone,
            quote.TotalAmountCents);
        var created = await GatewayErrors.CallAsync(() => _paymentGateway.CreateSubscriptionAsync(request));

        Attempt attempt;
        var toCancel = new List<string>();
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var now = _clock.UtcNow;
            var subscription = await LockCurrentAsync(companyId);
            if (subscription.IsBlocked)
                throw new CompanyBlockedException(isOwner: true);
            if ((subscription.Plan == target && subscription.BillingPeriod == targetPeriod)
                || !IsImmediate(subscription, target, targetPeriod))
                throw new ConflictException(PLAN_CHANGED_MESSAGE);
            // Corrida com outra requisição igual (clique duplo): a primeira vale.
            if (await FindSamePendingAttemptAsync(companyId, target, targetPeriod.Value, method.Value) != null)
                throw new PaymentPendingException();

            attempt = await RecordAttemptAsync(subscription, target, targetPeriod.Value, method.Value, created, userId, now, toCancel,
                quote);
            await _unitOfWork.CommitAsync();
        }
        catch (Exception ex)
        {
            await _unitOfWork.RollbackAsync();
            await CompensateAsync(companyId, created.ProviderSubscriptionId);
            if (ex is PaymentPendingException { Payment: null })
                throw await PendingConflictAsync(companyId);
            throw;
        }

        await CancelAtProviderAsync(toCancel);
        if (attempt.Declined)
            throw new PaymentRefusedException(await DetailAsync(companyId, attempt.Payment));
        return await BuildChangeResultAsync(companyId, ResultOf(attempt.Payment), attempt.Payment);
    }

    /// <summary>
    /// Contratação/upgrade com cartão (R-01, plan.md › Fluxos-chave): (1) transação curta com trava grava a tentativa
    /// <c>Pending</c> (índice único: uma por empresa; a mesma já pendente → 409; outra → cancelada); (2) fora da trava,
    /// cria a assinatura com o cartão e o <c>remoteIp</c> (a 1ª cobrança é capturada na criação); (3) recusa →
    /// <c>Declined</c> + 402; dados rejeitados → <c>Canceled</c> + 400 <c>card_invalid</c> (nunca reenviado);
    /// indisponível → <c>Canceled</c> + 503; (4) aprovada/em análise → grava ids, bandeira e final (falha → cancela a
    /// assinatura órfã e estorna a captura); (5) aprovada → aplica pelo ponto único (relê no provedor e confere o valor).
    /// </summary>
    private async Task<PaymentCheckoutResult> ChangeWithCardAsync(long companyId, long userId, PlanCode target, BillingPeriod period,
        PaymentInsertInfo payment, string customerId, Company company)
    {
        // R-10: cartão salvo (decifrado só aqui) ou "salvar este" (tokeniza antes de cobrar), fora da trava.
        var prepared = await PrepareCardAsync(companyId, payment, customerId);

        // (1) Tentativa pendente antes de falar com o provedor (valor com o crédito proporcional, R-03).
        Payment attempt;
        var toCancel = new List<string>();
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var now = _clock.UtcNow;
            var subscription = await LockCurrentAsync(companyId);
            if (subscription.IsBlocked)
                throw new CompanyBlockedException(isOwner: true);
            if ((subscription.Plan == target && subscription.BillingPeriod == period) || !IsImmediate(subscription, target, period))
                throw new ConflictException(PLAN_CHANGED_MESSAGE);
            if (await FindSamePendingAttemptAsync(companyId, target, period, PaymentMethod.CreditCard) != null)
                throw new PaymentPendingException();

            var quote = await QuoteAsync(subscription, target, period);
            toCancel.AddRange(await CancelPendingAttemptsAsync(companyId, REPLACED_REASON, now));
            attempt = await InsertAttemptAsync(new Payment
            {
                CompanyId = companyId,
                Kind = subscription.Plan == PlanCode.Free ? PaymentKind.Contract : PaymentKind.Change,
                Plan = target,
                BillingPeriod = period,
                ListAmountCents = quote.ListAmountCents,
                ProrationCreditCents = quote.ProrationCreditCents,
                AmountCents = quote.TotalAmountCents,
                Method = PaymentMethod.CreditCard,
                PaidWithSavedCard = prepared.UsesSavedCard,
                Status = PaymentStatus.Pending,
                DueDate = BrasiliaToday(),
                LastSyncedAt = now,
                CreatedByUserId = userId,
                CreatedAt = now,
                UpdatedAt = now
            });
            await _unitOfWork.CommitAsync();
        }
        catch (Exception ex)
        {
            await _unitOfWork.RollbackAsync();
            if (ex is PaymentPendingException { Payment: null })
                throw await PendingConflictAsync(companyId);
            throw;
        }

        await CancelAtProviderAsync(toCancel);

        // (2) Provedor fora da trava.
        var request = BuildSubscriptionRequest(companyId, customerId, target, period, PaymentMethod.CreditCard, company.TimeZone,
            attempt.AmountCents);
        request.Card = prepared.Card;
        GatewaySubscriptionResult created;
        try
        {
            created = await _paymentGateway.CreateSubscriptionAsync(request);
        }
        catch (PaymentGatewayFailureException failure)
        {
            await CloseAttemptAsync(attempt.PaymentId, PaymentStatus.Canceled, PAYMENT_UNAVAILABLE_REASON);
            _logger.LogWarning("Cartão da tentativa {PaymentId} da empresa {CompanyId} não processado: provedor {Kind}.",
                attempt.PaymentId, companyId, failure.Kind);
            throw GatewayErrors.Translate(failure) is PayerInvalidException ? new CardInvalidException() : new PaymentUnavailableException();
        }

        // (3) Recusa e dados rejeitados: a assinatura não existe no provedor.
        if (created.Outcome == GatewayCardOutcome.Refused)
        {
            var declined = await CloseAttemptAsync(attempt.PaymentId, PaymentStatus.Declined, CARD_REFUSED_REASON, created.FirstPayment,
                prepared);
            _logger.LogInformation("Cartão recusado na tentativa {PaymentId} da empresa {CompanyId} ({Plan}/{Period}), usuário {UserId}.",
                attempt.PaymentId, companyId, target, period, userId);
            // Recusa com o cartão salvo: ele continua salvo (R-10); a mensagem diz que foi o salvo.
            throw new PaymentRefusedException(await DetailAsync(companyId, declined), prepared.UsesSavedCard);
        }

        if (created.Outcome == GatewayCardOutcome.Invalid)
        {
            await CloseAttemptAsync(attempt.PaymentId, PaymentStatus.Canceled, CARD_INVALID_REASON);
            throw new CardInvalidException();
        }

        // (4) Aprovada ou em análise: liga a tentativa à assinatura e à 1ª cobrança.
        var first = created.FirstPayment;
        Payment recorded;
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var now = _clock.UtcNow;
            await LockCurrentAsync(companyId);
            recorded = await _billingRepository.GetPaymentAsync(attempt.PaymentId)
                       ?? throw new InvalidOperationException("Tentativa de troca não encontrada.");
            if (recorded.Status != PaymentStatus.Pending)
                throw new ConflictException(PLAN_CHANGED_MESSAGE); // cancelada por outra escolha enquanto o cartão era processado
            recorded.ProviderPaymentId = first.ProviderPaymentId;
            recorded.ProviderSubscriptionId = created.ProviderSubscriptionId;
            recorded.CardBrand = first.CardBrand ?? prepared.Brand;
            recorded.CardLast4 = first.CardLast4 ?? prepared.Last4;
            recorded.DueDate = first.DueDate ?? recorded.DueDate;
            recorded.LastSyncedAt = now;
            recorded.UpdatedAt = now;
            await _billingRepository.UpdatePaymentAsync(recorded);
            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            await CompensateAsync(companyId, created.ProviderSubscriptionId,
                created.Outcome == GatewayCardOutcome.Approved ? first.ProviderPaymentId : null);
            throw;
        }

        // R-10: aceita (aprovada ou em análise) → grava o cartão salvo; falha não desfaz a compra (cardSaved = false).
        var cardSaved = await _savedCards.SaveAsync(companyId, userId, prepared, recorded.PaymentId);

        // (5) Aprovada: ponto único (relê, confere o valor, applied_at). Em análise: o aviso/polling aplica depois.
        if (created.Outcome == GatewayCardOutcome.Approved)
            await _paymentEvents().ApplyAsync(first.ProviderPaymentId, created.ProviderSubscriptionId);
        else
            _logger.LogInformation("Cartão da tentativa {PaymentId} da empresa {CompanyId} em análise.", recorded.PaymentId, companyId);

        var final = await _billingRepository.GetPaymentAsync(recorded.PaymentId) ?? recorded;
        return await BuildChangeResultAsync(companyId, ResultOf(final), final, cardSaved);
    }

    /// <summary>
    /// Encerra a tentativa de troca ainda pendente (transação curta com trava): <c>Declined</c> (com o histórico da
    /// recusa) ou <c>Canceled</c>, com motivo fixo. Devolve a cobrança como ficou.
    /// </summary>
    private async Task<Payment> CloseAttemptAsync(long paymentId, PaymentStatus status, string reason, GatewayPaymentInfo? remote = null,
        PreparedCard? card = null)
    {
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var now = _clock.UtcNow;
            var payment = await _billingRepository.GetPaymentAsync(paymentId)
                          ?? throw new InvalidOperationException("Tentativa de troca não encontrada.");
            var subscription = await LockCurrentAsync(payment.CompanyId);
            payment = await _billingRepository.GetPaymentAsync(paymentId) ?? payment;
            if (payment.Status == PaymentStatus.Pending)
            {
                payment.Status = status;
                payment.FailureReason = reason;
                payment.CanceledAt = now;
                payment.CardBrand ??= remote?.CardBrand ?? card?.Brand;
                payment.CardLast4 ??= remote?.CardLast4 ?? card?.Last4;
                payment.UpdatedAt = now;
                await _billingRepository.UpdatePaymentAsync(payment);
                if (status == PaymentStatus.Declined)
                {
                    var kind = payment.Plan > subscription.Plan ? PlanChangeKind.Upgrade : PlanChangeKind.PeriodChange;
                    await RecordAsync(payment.CompanyId, kind, subscription.Plan, subscription.BillingPeriod, payment.Plan,
                        payment.BillingPeriod, payment.AmountCents, PaymentResult.Declined, null, payment.CreatedByUserId, now,
                        paymentId: payment.PaymentId);
                }
            }

            await _unitOfWork.CommitAsync();
            return payment;
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }
    }

    /// <summary>
    /// Cartão do bloco de pagamento → porta (R-10): digitado (titular vazio = dados de cobrança da empresa), token novo
    /// (<c>saveCard</c>) ou o cartão salvo (<c>useSavedCard</c>), com o <c>remoteIp</c> da requisição. Sem dados de
    /// cobrança → <c>billing_profile_required</c>. Fora da trava (a tokenização vai ao provedor).
    /// </summary>
    private async Task<PreparedCard> PrepareCardAsync(long companyId, PaymentInsertInfo payment, string? customerId)
    {
        var profile = await _billingRepository.GetProfileAsync(companyId) ?? throw new BillingProfileRequiredException();
        return await _savedCards.PrepareAsync(companyId, payment, profile, customerId, RemoteIp());
    }

    /// <summary>R-07: pagamento desligado (provedor sem chave) → 503 <c>payment_unavailable</c> nas ações que cobram.</summary>
    private void EnsurePaymentsEnabled()
    {
        if (_paymentGateway.Mode == GatewayCodes.MODE_DISABLED)
            throw new PaymentUnavailableException();
    }

    private bool PaymentsDisabled => _paymentGateway.Mode == GatewayCodes.MODE_DISABLED;

    /// <summary>IP do comprador (R-01): obrigatório no provedor; fora de uma requisição HTTP fica vazio (o provedor recusa).</summary>
    private string RemoteIp()
    {
        var ip = _clientIp.GetRemoteIp();
        if (string.IsNullOrWhiteSpace(ip))
            _logger.LogWarning("Pagamento com cartão sem IP do comprador.");
        return ip ?? string.Empty;
    }

    /// <summary>
    /// R-11: tentativa de troca pendente igual (mesmo plano, periodicidade e meio) ou cartão ainda em processamento
    /// (pendente sem cobrança no provedor). Leitura sem trava.
    /// </summary>
    private async Task<Payment?> FindSamePendingAttemptAsync(long companyId, PlanCode plan, BillingPeriod period, PaymentMethod method)
    {
        var open = await _billingRepository.GetOpenChangeAttemptAsync(companyId);
        if (open == null || open.Status != PaymentStatus.Pending)
            return null;
        var inFlightCard = open.Method == PaymentMethod.CreditCard && string.IsNullOrEmpty(open.ProviderPaymentId);
        return inFlightCard || (open.Plan == plan && open.BillingPeriod == period && open.Method == method) ? open : null;
    }

    /// <summary>409 <c>payment_pending</c> com a tentativa pendente atual (se ainda existir).</summary>
    private async Task<PaymentPendingException> PendingConflictAsync(long companyId)
    {
        var open = await _billingRepository.GetOpenChangeAttemptAsync(companyId);
        return new PaymentPendingException(open == null ? null : await DetailAsync(companyId, open));
    }

    /// <summary>Insere a tentativa; a segunda pendente da empresa (índice único) → 409 <c>payment_pending</c>.</summary>
    private async Task<Payment> InsertAttemptAsync(Payment payment)
    {
        try
        {
            return await _billingRepository.InsertPaymentAsync(payment);
        }
        catch (UniqueConstraintViolationException)
        {
            throw new PaymentPendingException();
        }
    }

    /// <summary>
    /// Grava a tentativa de troca (com a assinatura travada): cancela a tentativa pendente anterior (FR-007; só se a nova
    /// não foi recusada), insere a cobrança e, se o provedor já confirmou (simulado), aplica como no webhook. Recusada →
    /// histórico com <see cref="PaymentResult.Declined"/> e <see cref="Attempt.Declined"/> (402 após o commit).
    /// Assinaturas a cancelar no provedor depois do commit vão para <paramref name="toCancel"/>.
    /// </summary>
    private async Task<Attempt> RecordAttemptAsync(
        CompanySubscription subscription, PlanCode target, BillingPeriod targetPeriod, PaymentMethod method,
        GatewaySubscriptionResult created, long userId, DateTime now, List<string> toCancel, ProrationQuote quote,
        PreparedCard? card = null)
    {
        var first = created.FirstPayment;
        var status = PaymentMapper.ParseStatus(first.Status);
        var amount = quote.TotalAmountCents;
        var declined = status is PaymentStatus.Declined or PaymentStatus.Canceled
                       || created.Outcome is GatewayCardOutcome.Refused or GatewayCardOutcome.Invalid;

        if (!declined)
            toCancel.AddRange(await CancelPendingAttemptsAsync(subscription.CompanyId, REPLACED_REASON, now));

        var payment = await InsertAttemptAsync(new Payment
        {
            CompanyId = subscription.CompanyId,
            Kind = subscription.Plan == PlanCode.Free ? PaymentKind.Contract : PaymentKind.Change,
            Plan = target,
            BillingPeriod = targetPeriod,
            ListAmountCents = quote.ListAmountCents,
            ProrationCreditCents = quote.ProrationCreditCents,
            AmountCents = amount,
            Method = method,
            Status = declined ? PaymentStatus.Declined : PaymentStatus.Pending,
            DueDate = first.DueDate ?? DateOnly.FromDateTime(now),
            ProviderPaymentId = string.IsNullOrEmpty(first.ProviderPaymentId) ? null : first.ProviderPaymentId,
            ProviderSubscriptionId = string.IsNullOrEmpty(created.ProviderSubscriptionId) ? null : created.ProviderSubscriptionId,
            CardBrand = method == PaymentMethod.CreditCard ? first.CardBrand ?? card?.Brand : null,
            CardLast4 = method == PaymentMethod.CreditCard ? first.CardLast4 ?? card?.Last4 : null,
            PaidWithSavedCard = card?.UsesSavedCard == true,
            FailureReason = declined ? (method == PaymentMethod.CreditCard ? CARD_REFUSED_REASON : PAYMENT_DECLINED_MESSAGE) : null,
            LastSyncedAt = now,
            CreatedByUserId = userId,
            CanceledAt = declined ? now : null,
            CreatedAt = now,
            UpdatedAt = now
        });

        if (declined)
        {
            var kind = target > subscription.Plan ? PlanChangeKind.Upgrade : PlanChangeKind.PeriodChange;
            await RecordAsync(subscription.CompanyId, kind, subscription.Plan, subscription.BillingPeriod, target, targetPeriod,
                amount, PaymentResult.Declined, payment.ProviderPaymentId, userId, now, paymentId: payment.PaymentId);
            if (!string.IsNullOrEmpty(created.ProviderSubscriptionId))
                toCancel.Add(created.ProviderSubscriptionId);
            _logger.LogInformation("Pagamento recusado na troca da empresa {CompanyId} para {Plan}/{Period} pelo usuário {UserId} ({PaymentId}).",
                subscription.CompanyId, target, targetPeriod, userId, payment.PaymentId);
            return new Attempt(payment, true);
        }

        if (status == PaymentStatus.Confirmed)
            await ActivateChangeAsync(subscription, payment, now);
        else
        {
            _logger.LogInformation("Cobrança {PaymentId} ({Method}) aguardando pagamento: empresa {CompanyId} → {Plan}/{Period}, usuário {UserId}.",
                payment.PaymentId, method, subscription.CompanyId, target, targetPeriod, userId);
        }

        return new Attempt(payment, false);
    }

    public async Task<bool> ActivateChangeAsync(CompanySubscription subscription, Payment payment, DateTime at)
    {
        // R-04: ponto único — só quem marca applied_at aplica (webhook, polling, cartão e conciliação simultâneos).
        if (!await _billingRepository.TryMarkAppliedAsync(payment.PaymentId, at))
        {
            _logger.LogInformation("Cobrança {PaymentId} da empresa {CompanyId} já aplicada: sem efeito.", payment.PaymentId, payment.CompanyId);
            return false;
        }

        var wasBlocked = subscription.IsBlocked;
        var kind = payment.Plan == subscription.Plan ? PlanChangeKind.PeriodChange : PlanChangeKind.Upgrade;
        var (fromPlan, fromPeriod) = (subscription.Plan, subscription.BillingPeriod);
        var previous = subscription.ProviderSubscriptionId;

        // Um upgrade cancela a troca agendada (FR-017a) e a vigência recomeça na confirmação (FR-016, US1 cenário 6).
        subscription.ClearScheduledChange();
        subscription.StartPeriod(payment.Plan, payment.BillingPeriod, at);
        subscription.PaymentMethod = payment.Method;
        subscription.ProviderSubscriptionId = payment.ProviderSubscriptionId;
        subscription.ProviderCancelPendingAt = null; // a antiga é cancelada abaixo, depois do commit
        subscription.CardBrand = payment.Method == PaymentMethod.CreditCard ? payment.CardBrand : null;
        subscription.CardLast4 = payment.Method == PaymentMethod.CreditCard ? payment.CardLast4 : null;
        // FR-027: com crédito proporcional na 1ª cobrança, as renovações voltam ao preço cheio (ajustado após o commit).
        subscription.FullAmountCents = payment.ProrationCreditCents > 0 ? payment.ListAmountCents : null;
        subscription.UpdatedAt = at;
        await _subscriptionRepository.UpdateAsync(subscription);

        payment.Status = PaymentStatus.Confirmed;
        payment.ConfirmedAt ??= at;
        payment.AppliedAt ??= at;
        payment.PeriodStart = subscription.CurrentPeriodStart;
        payment.PeriodEnd = subscription.CurrentPeriodEnd;
        payment.FailureReason = null;
        payment.UpdatedAt = at;
        await _billingRepository.UpdatePaymentAsync(payment);

        await RecordAsync(subscription.CompanyId, kind, fromPlan, fromPeriod, payment.Plan, payment.BillingPeriod,
            payment.AmountCents, PaymentResult.Approved, payment.ProviderPaymentId, payment.CreatedByUserId, at,
            paymentId: payment.PaymentId, validUntil: subscription.CurrentPeriodEnd);
        _logger.LogInformation("Empresa {CompanyId} passou de {FromPlan}/{FromPeriod} para {Plan}/{Period} ({Kind}) pela cobrança {PaymentId}.",
            subscription.CompanyId, fromPlan, fromPeriod, payment.Plan, payment.BillingPeriod, kind, payment.PaymentId);

        // Tentativa anterior ao bloqueio confirmada depois dele: a vigência nova encerra o bloqueio e as renovações
        // abertas da assinatura antiga deixam de valer.
        if (wasBlocked)
        {
            await CancelOpenRenewalsAsync(subscription.CompanyId, CHANGE_REPLACED_RENEWAL_REASON, at);
            await UnblockAsync(subscription, at);
        }

        // Depois do commit: cancela a assinatura antiga e alinha o ciclo (e o valor cheio) da nova ao fim da vigência.
        if (previous != null && previous != payment.ProviderSubscriptionId)
            _unitOfWork.AfterCommit(() => _paymentGateway.CancelSubscriptionAsync(previous));
        await AlignNextDueDateAfterCommitAsync(subscription);
        return true;
    }

    /// <summary>Marca como canceladas as tentativas de troca pendentes; devolve as assinaturas a cancelar no provedor.</summary>
    private async Task<List<string>> CancelPendingAttemptsAsync(long companyId, string reason, DateTime now)
    {
        var toCancel = new List<string>();
        foreach (var pending in await _billingRepository.ListPendingChangeAttemptsAsync(companyId))
        {
            pending.Status = PaymentStatus.Canceled;
            pending.CanceledAt = now;
            pending.FailureReason = reason;
            pending.UpdatedAt = now;
            await _billingRepository.UpdatePaymentAsync(pending);
            await _savedCards.ForgetIfSavedByAsync(pending); // R-10: a cobrança que salvou terminou sem pagamento
            if (!string.IsNullOrEmpty(pending.ProviderSubscriptionId))
                toCancel.Add(pending.ProviderSubscriptionId);
            _logger.LogInformation("Tentativa de troca {PaymentId} da empresa {CompanyId} cancelada: {Reason}",
                pending.PaymentId, companyId, reason);
        }

        return toCancel;
    }

    /// <summary>
    /// Cliente da empresa no provedor (FR-002): reaproveita o já criado; senão exige os dados de cobrança
    /// (<c>billing_profile_required</c>), cria/reaproveita no provedor (com as notificações do provedor desligadas, R-06)
    /// e grava o id. Cliente antigo ainda com notificações → desliga agora (melhor esforço; a rotina diária repete). 400 do
    /// provedor → <c>payer_invalid</c> (mensagem fixa). Chamado fora de transação (salvo no simulado, que não faz rede).
    /// </summary>
    public async Task<string> EnsureCustomerAsync(long companyId)
    {
        var profile = await _billingRepository.GetProfileAsync(companyId) ?? throw new BillingProfileRequiredException();
        if (!string.IsNullOrEmpty(profile.ProviderCustomerId))
        {
            if (profile.ProviderNotificationsDisabledAt == null)
                await TryDisableNotificationsAsync(profile);
            return profile.ProviderCustomerId;
        }

        var customerId = await GatewayErrors.CallAsync(() => _paymentGateway.EnsureCustomerAsync(BillingService.ToCustomerRequest(profile)));
        var now = _clock.UtcNow;
        profile.ProviderCustomerId = customerId;
        // A criação/atualização do cliente já vai com notificationDisabled (R-06).
        profile.ProviderNotificationsDisabledAt = IsSimulated ? null : now;
        profile.UpdatedAt = now;
        await _billingRepository.UpdateProfileAsync(profile);
        _logger.LogInformation("Empresa {CompanyId} ligada ao cliente {CustomerId} no provedor de pagamento.", companyId, customerId);
        return customerId;
    }

    public async Task<bool> EnsureProviderNotificationsDisabledAsync(long companyId)
    {
        var profile = await _billingRepository.GetProfileAsync(companyId);
        if (profile == null || string.IsNullOrEmpty(profile.ProviderCustomerId) || profile.ProviderNotificationsDisabledAt != null)
            return false;
        return await TryDisableNotificationsAsync(profile);
    }

    /// <summary>
    /// R-06: desliga e-mails/SMS do provedor para o cliente e marca <c>provider_notifications_disabled_at</c>. Simulado ou
    /// desligado → nada; falha do provedor → só loga (a rotina diária tenta de novo).
    /// </summary>
    private async Task<bool> TryDisableNotificationsAsync(CompanyBillingProfile profile)
    {
        if (IsSimulated || PaymentsDisabled || !IsRealProviderId(profile.ProviderCustomerId))
            return false;
        try
        {
            await _paymentGateway.DisableCustomerNotificationsAsync(profile.ProviderCustomerId!);
        }
        catch (PaymentGatewayFailureException ex)
        {
            _logger.LogWarning("Notificações do provedor da empresa {CompanyId} não desligadas agora ({Kind}); a rotina diária repete.",
                profile.CompanyId, ex.Kind);
            return false;
        }

        profile.ProviderNotificationsDisabledAt = _clock.UtcNow;
        await _billingRepository.UpdateProfileAsync(profile);
        _logger.LogInformation("Notificações do provedor desligadas para a empresa {CompanyId}.", profile.CompanyId);
        return true;
    }

    /// <summary>
    /// Assinatura do plano no provedor (R-08): 1ª cobrança vence hoje (PIX e cartão) ou em
    /// <c>Payments:BoletoDueDays</c> dias (boleto), em data de Brasília.
    /// </summary>
    private GatewaySubscriptionRequest BuildSubscriptionRequest(
        long companyId, string? customerId, PlanCode plan, BillingPeriod period, PaymentMethod method, string timeZone,
        int? amountCents = null)
    {
        return new GatewaySubscriptionRequest
        {
            CompanyId = companyId,
            CustomerId = customerId,
            Plan = PlanCatalog.CodeOf(plan),
            BillingPeriod = PlanCatalog.CodeOf(period)!,
            AmountCents = amountCents ?? PlanCatalog.PriceCents(plan, period),
            Method = PaymentMapper.CodeOf(method),
            NextDueDate = PaymentMapper.FirstDueDate(method, BrasiliaToday(), _paymentsSettings.BoletoDueDays),
            Description = $"Pontua — plano {PlanCatalog.Get(plan).Name} {(period == BillingPeriod.Yearly ? "anual" : "mensal")}"
        };
    }

    private DateOnly BrasiliaToday() => _companyClock.TodayLocal(PaymentMapper.BRASILIA_TIME_ZONE);

    /// <summary>
    /// Compensação: a assinatura criada no provedor não foi gravada no Pontua — cancela (melhor esforço) e, se a 1ª
    /// cobrança já foi capturada no cartão, estorna.
    /// </summary>
    private async Task CompensateAsync(long companyId, string providerSubscriptionId, string? capturedPaymentId = null)
    {
        if (string.IsNullOrEmpty(providerSubscriptionId))
            return;
        try
        {
            await _paymentGateway.CancelSubscriptionAsync(providerSubscriptionId);
            _logger.LogWarning("Assinatura {SubscriptionId} da empresa {CompanyId} cancelada no provedor (compensação).",
                providerSubscriptionId, companyId);
        }
        catch (Exception ex)
        {
            _logger.LogError("Falha ao cancelar a assinatura órfã {SubscriptionId} da empresa {CompanyId} no provedor ({ExceptionType}).",
                providerSubscriptionId, companyId, ex.GetType().Name);
        }

        if (string.IsNullOrEmpty(capturedPaymentId))
            return;
        try
        {
            await _paymentGateway.RefundPaymentAsync(capturedPaymentId);
            _logger.LogWarning("Cobrança {PaymentId} da empresa {CompanyId} estornada (compensação).", capturedPaymentId, companyId);
        }
        catch (Exception ex)
        {
            _logger.LogError("Falha ao estornar a cobrança {PaymentId} da empresa {CompanyId}: estornar manualmente ({ExceptionType}).",
                capturedPaymentId, companyId, ex.GetType().Name);
        }
    }

    /// <summary>Cancela no provedor, depois do commit, as assinaturas substituídas (melhor esforço; FR-016 cobre o resto).</summary>
    private async Task CancelAtProviderAsync(IEnumerable<string> providerSubscriptionIds)
    {
        foreach (var id in providerSubscriptionIds.Where(id => !string.IsNullOrEmpty(id)).Distinct())
        {
            try
            {
                await _paymentGateway.CancelSubscriptionAsync(id);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Falha ao cancelar a assinatura {SubscriptionId} no provedor de pagamento ({ExceptionType}).",
                    id, ex.GetType().Name);
            }
        }
    }

    /// <summary>
    /// Resposta das ações que cobram (contracts/api.md): resultado, a cobrança (com PIX/boleto prontos quando aberta), o
    /// plano atualizado e, quando o responsável pediu para salvar o cartão, <c>cardSaved</c> + mensagem fixa (R-10; nulo
    /// quando não pediu ou o cartão salvo está desligado).
    /// </summary>
    private async Task<PaymentCheckoutResult> BuildChangeResultAsync(long companyId, string result, Payment? payment, bool? cardSaved = null)
    {
        var overview = await BuildOverviewAsync(companyId, canManage: true);
        return new PaymentCheckoutResult
        {
            Result = result,
            Payment = payment == null ? null : await DetailAsync(companyId, payment),
            Overview = overview,
            CardSaved = cardSaved,
            CardSavedMessage = CardSavedMessage(cardSaved)
        };
    }

    /// <summary>Mensagem fixa de <c>cardSaved</c> (contracts/api.md).</summary>
    public static string? CardSavedMessage(bool? cardSaved) => cardSaved switch
    {
        true => PaymentCheckoutResult.CARD_SAVED_MESSAGE,
        false => PaymentCheckoutResult.CARD_NOT_SAVED_MESSAGE,
        null => null
    };

    /// <summary>Cobrança → <see cref="PaymentDetailInfo"/> (datas no fuso da empresa; instruções se aberta).</summary>
    private async Task<PaymentDetailInfo> DetailAsync(long companyId, Payment payment)
    {
        var company = await RequireCompanyAsync(companyId);
        return await PaymentMapper.ToDetailWithInstructionsAsync(payment, _companyClock, company.TimeZone, _paymentGateway, _logger,
            _paymentsSettings.PixExpirationHours);
    }

    private static string ResultOf(Payment payment) =>
        payment.Status == PaymentStatus.Confirmed ? PlanCodes.RESULT_APPLIED : PlanCodes.RESULT_PENDING;

    /// <summary>Mesmo plano e periodicidade → 400 no campo <c>plan</c>; senão devolve <c>true</c> (para encadear).</summary>
    private static bool EnsureNotSamePlan(CompanySubscription subscription, PlanCode target, BillingPeriod? targetPeriod)
    {
        if (subscription.Plan == target && subscription.BillingPeriod == targetPeriod)
            throw new Exceptions.ValidationException("plan", SAME_PLAN_MESSAGE);
        return true;
    }

    private bool IsSimulated => _paymentGateway.Mode == GatewayCodes.MODE_SIMULATED;

    private sealed record Attempt(Payment Payment, bool Declined);

    public async Task CancelScheduledAsync(long companyId, long userId)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);

        // R-03: desfaz no provedor (valor/ciclo do plano atual, sem data final) antes de gravar; falha → 503.
        var current = await GetCurrentAsync(companyId);
        // R-07: pagamento desligado → só no Pontua; a rotina diária realinha o valor quando a chave voltar.
        var providerSubscription = IsSimulated || PaymentsDisabled || !current.HasScheduledChange ? null : RealProviderSubscription(current);
        if (providerSubscription != null)
        {
            var company = await RequireCompanyAsync(companyId);
            await GatewayErrors.CallAsync(() => _paymentGateway.UpdateSubscriptionAsync(providerSubscription,
                ProviderState(current.Plan, current.BillingPeriod, null, null, current.CurrentPeriodEnd, company.TimeZone)));
        }

        try
        {
            await CancelScheduledInTransactionAsync(companyId, userId);
        }
        catch
        {
            if (providerSubscription != null)
                await RestoreProviderStateAsync(providerSubscription, current);
            throw;
        }
    }

    private async Task CancelScheduledInTransactionAsync(long companyId, long userId)
    {
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var now = _clock.UtcNow;
            var subscription = await LockCurrentAsync(companyId);
            if (subscription.HasScheduledChange)
            {
                var (toPlan, toPeriod) = (subscription.ScheduledPlan!.Value, subscription.ScheduledBillingPeriod);
                subscription.ClearScheduledChange();
                subscription.UpdatedAt = now;
                await _subscriptionRepository.UpdateAsync(subscription);
                await RecordAsync(companyId, PlanChangeKind.DowngradeCanceled, subscription.Plan, subscription.BillingPeriod,
                    toPlan, toPeriod, 0, PaymentResult.NotApplicable, null, userId, now);
                _logger.LogInformation("Troca agendada para {Plan} cancelada na empresa {CompanyId} pelo usuário {UserId}.",
                    toPlan, companyId, userId);
            }

            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }
    }

    /// <summary>Plano maior, ou mesmo plano de mensal para anual: vale já (FR-016). O resto é redução agendada.</summary>
    public static bool IsImmediate(CompanySubscription subscription, PlanCode target, BillingPeriod? targetPeriod) =>
        target > subscription.Plan ||
        (target == subscription.Plan && subscription.BillingPeriod == BillingPeriod.Monthly && targetPeriod == BillingPeriod.Yearly);

    /// <summary>Agenda a redução para o fim do período se a empresa cabe no destino (FR-017, FR-017b, FR-018).</summary>
    private async Task ScheduleAsync(
        CompanySubscription subscription, PlanCode target, BillingPeriod? targetPeriod, long userId, DateTime now)
    {
        var destination = PlanCatalog.Get(target);
        var gap = PlanCatalog.Gap(destination, await GetUsageAsync(subscription.CompanyId));
        if (!gap.Fits)
            throw new PlanLimitException(PlanLimitException.PLAN_DOWNGRADE_BLOCKED, DowngradeBlockedMessage(gap, destination.Name), gap);

        subscription.ScheduledPlan = target;
        subscription.ScheduledBillingPeriod = targetPeriod;
        subscription.ScheduledByUserId = userId;
        subscription.ScheduledAt = now;
        subscription.UpdatedAt = now;
        await _subscriptionRepository.UpdateAsync(subscription);
        await RecordAsync(subscription.CompanyId, PlanChangeKind.DowngradeScheduled, subscription.Plan, subscription.BillingPeriod,
            target, targetPeriod, 0, PaymentResult.NotApplicable, null, userId, now, effectiveAt: subscription.CurrentPeriodEnd);

        // R-03 / FR-009: Grátis agendado não paga mais nada — cancela a renovação já gerada para depois do fim.
        if (target == PlanCode.Free && !IsSimulated && subscription.CurrentPeriodEnd != null)
            await CancelOpenRenewalsAsync(subscription.CompanyId, SCHEDULED_FREE_RENEWAL_REASON, now,
                startingFrom: subscription.CurrentPeriodEnd.Value);
        _logger.LogInformation("Troca para {Plan}/{Period} agendada para {EffectiveAt} na empresa {CompanyId} pelo usuário {UserId}.",
            target, targetPeriod, subscription.CurrentPeriodEnd, subscription.CompanyId, userId);
    }

    /// <summary>
    /// "Exclua 2 equipes e desative 10 colaboradores para mudar para o plano Equipe." — cita convites quando há vagas
    /// reservadas ("…desative 3 colaboradores ou revogue convites…") e cargos a excluir ou arquivar
    /// ("Exclua 1 equipe, exclua ou arquive 3 cargos e desative 2 colaboradores para mudar para o plano Grátis.").
    /// </summary>
    public static string DowngradeBlockedMessage(DowngradeGapInfo gap, string planName)
    {
        var parts = new List<string>();
        if (gap.TeamsToRemove > 0)
            parts.Add($"exclua {gap.TeamsToRemove} {(gap.TeamsToRemove == 1 ? "equipe" : "equipes")}");
        if (gap.PositionsToRemove > 0)
            parts.Add($"exclua ou arquive {gap.PositionsToRemove} {(gap.PositionsToRemove == 1 ? "cargo" : "cargos")}");
        if (gap.MembersToDeactivate > 0)
        {
            var members = $"desative {gap.MembersToDeactivate} {(gap.MembersToDeactivate == 1 ? "colaborador" : "colaboradores")}";
            parts.Add(gap.SeatsInInvitations > 0 ? $"{members} ou revogue convites" : members);
        }

        // "a e b"; com três partes, "a, b e c".
        var action = parts.Count <= 2
            ? string.Join(" e ", parts)
            : $"{string.Join(", ", parts.Take(parts.Count - 1))} e {parts[^1]}";
        return $"{char.ToUpperInvariant(action[0])}{action[1..]} para mudar para o plano {planName}.";
    }

    // ---------- Auxiliares ----------

    /// <summary>
    /// Assinatura atualizada para leitura: sem período vencido, lê sem trava; senão aplica a virada numa transação curta
    /// própria (a trava evita que duas réplicas renovem duas vezes). Dentro de uma transação, trava direto.
    /// </summary>
    private async Task<CompanySubscription> GetCurrentAsync(long companyId)
    {
        if (_unitOfWork.HasActiveTransaction)
            return await LockCurrentAsync(companyId);

        var current = await _subscriptionRepository.GetAsync(companyId);
        if (current != null && !NeedsTurnover(current, _clock.UtcNow))
            return current;

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var subscription = await LockCurrentAsync(companyId);
            await _unitOfWork.CommitAsync();
            return subscription;
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }
    }

    private async Task<PlanOverview> BuildOverviewAsync(long companyId, bool canManage)
    {
        var company = await RequireCompanyAsync(companyId);
        var subscription = await GetCurrentAsync(companyId);
        var usage = await GetUsageAsync(companyId);
        var limits = EffectiveLimits(subscription);

        // 005: cobrança aberta e dados de cobrança só para o responsável (FR-018).
        PaymentInfo? pendingPayment = null;
        SavedCardInfo? savedCard = null;
        var billingProfileComplete = false;
        if (canManage)
        {
            var open = await _billingRepository.GetOpenPaymentAsync(companyId);
            pendingPayment = open == null ? null : PaymentMapper.ToInfo(open, _companyClock, company.TimeZone);
            billingProfileComplete = await _billingRepository.HasProfileAsync(companyId);
            // R-10: só o responsável vê o cartão salvo (bandeira, final e data).
            savedCard = await _savedCards.GetInfoAsync(companyId, company.TimeZone);
        }

        return new PlanOverview
        {
            PaymentMode = _paymentGateway.Mode,
            Plans = PlanCatalog.All.Select(PlanCatalog.ToItem).ToList(),
            Subscription = new SubscriptionInfo
            {
                Plan = PlanCatalog.CodeOf(subscription.Plan),
                BillingPeriod = PlanCatalog.CodeOf(subscription.BillingPeriod),
                CurrentPeriodStart = _companyClock.LocalDate(subscription.CurrentPeriodStart, company.TimeZone),
                CurrentPeriodEnd = subscription.CurrentPeriodEnd == null
                    ? null
                    : _companyClock.LocalDate(subscription.CurrentPeriodEnd.Value, company.TimeZone),
                PaymentMethod = subscription.PaymentMethod == null ? null : PaymentMapper.CodeOf(subscription.PaymentMethod.Value),
                RenewalPaymentRequired = NeedsProviderSubscription(subscription) && InRenewalWindow(subscription, _clock.UtcNow),
                Blocked = subscription.BlockedAt == null
                    ? null
                    : new BlockedInfo
                    {
                        Since = _companyClock.LocalDate(subscription.BlockedAt.Value, company.TimeZone),
                        PaymentId = subscription.BlockedPaymentId
                    },
                Card = subscription.PaymentMethod == PaymentMethod.CreditCard
                    ? Pontua.DTO.Billing.CardInfo.From(subscription.CardBrand, subscription.CardLast4)
                    : null,
                ScheduledChange = ToScheduledInfo(subscription, company.TimeZone)
            },
            Usage = ToUsageInfo(usage),
            Limits = ToLimitsInfo(limits),
            OverLimit = PlanCatalog.IsOverLimit(PlanCatalog.Get(subscription.Plan), usage),
            CanManage = canManage,
            PendingPayment = pendingPayment,
            BillingProfileComplete = billingProfileComplete,
            Payments = ToPaymentsAvailability(_paymentGateway.Mode, _paymentsSettings.MinimumChargeCents, _savedCards.IsEnabled),
            SavedCard = savedCard
        };
    }

    /// <summary>
    /// 008: formas disponíveis conforme o modo (desligado → nenhuma). Cartão salvo só com a chave de cifragem
    /// (<c>Security:SecretEncryptionKey</c>) e o pagamento ligado; o mínimo vem de <c>Payments:MinimumChargeCents</c>.
    /// </summary>
    public static PaymentsAvailabilityInfo ToPaymentsAvailability(string paymentMode,
        int minimumChargeCents = PaymentMapper.DEFAULT_MINIMUM_CHARGE_CENTS, bool savedCardEnabled = false)
    {
        var enabled = paymentMode != GatewayCodes.MODE_DISABLED;
        return new PaymentsAvailabilityInfo
        {
            Enabled = enabled,
            Methods = enabled ? GatewayCodes.METHODS.ToList() : new List<string>(),
            SavedCardEnabled = enabled && savedCardEnabled,
            MinimumChargeCents = minimumChargeCents
        };
    }

    private ScheduledChangeInfo? ToScheduledInfo(CompanySubscription subscription, string timeZone)
    {
        if (!subscription.HasScheduledChange || subscription.CurrentPeriodEnd == null)
            return null;
        return new ScheduledChangeInfo
        {
            Plan = PlanCatalog.CodeOf(subscription.ScheduledPlan!.Value),
            BillingPeriod = PlanCatalog.CodeOf(subscription.ScheduledBillingPeriod),
            EffectiveAt = _companyClock.LocalDate(subscription.CurrentPeriodEnd.Value, timeZone)
        };
    }

    private static PlanUsageInfo ToUsageInfo(PlanUsage usage) => new()
    {
        Members = usage.Members,
        ReservedSeats = usage.ReservedSeats,
        Teams = usage.Teams,
        Positions = usage.Positions
    };

    private static PlanLimitsInfo ToLimitsInfo(PlanLimits limits) => new()
    {
        MaxTeams = limits.MaxTeams,
        MaxMembers = limits.MaxMembers,
        MaxPositions = limits.MaxPositions
    };

    /// <summary>
    /// Grava o histórico (ponto único, 004 › FR-004) e, para as ações do responsável, enfileira o email de plano na
    /// mesma transação (007, R-10 / T028) — ver <see cref="EnqueuePlanEmailAsync"/>.
    /// </summary>
    private async Task<PlanChange> RecordAsync(
        long companyId,
        PlanChangeKind kind,
        PlanCode? fromPlan,
        BillingPeriod? fromPeriod,
        PlanCode toPlan,
        BillingPeriod? toPeriod,
        int amountCents,
        PaymentResult paymentResult,
        string? paymentReference,
        long? changedByUserId,
        DateTime createdAt,
        DateTime? effectiveAt = null,
        long? paymentId = null,
        DateTime? validUntil = null,
        bool ownerDowngradeNow = false)
    {
        var change = await _subscriptionRepository.InsertChangeAsync(new PlanChange
        {
            CompanyId = companyId,
            Kind = kind,
            FromPlan = fromPlan,
            FromBillingPeriod = fromPeriod,
            ToPlan = toPlan,
            ToBillingPeriod = toPeriod,
            AmountCents = amountCents,
            PaymentResult = paymentResult,
            PaymentReference = paymentReference,
            ChangedByUserId = changedByUserId,
            CreatedAt = createdAt,
            EffectiveAt = effectiveAt,
            PaymentId = paymentId
        });
        await EnqueuePlanEmailAsync(change, validUntil, ownerDowngradeNow);
        return change;
    }

    /// <summary>
    /// Emails de plano (007, R-10; FR-022–FR-024), só para ações do responsável, ao responsável atual da empresa, com
    /// dedupe <c>plan:{planChangeId}</c>:
    /// <list type="bullet">
    /// <item><c>Upgrade</c>/<c>PeriodChange</c> aprovados (cartão síncrono, webhook ou reconciliação — todos passam por
    /// <see cref="ActivateChangeAsync"/>) → <c>plan-upgraded</c>;</item>
    /// <item><c>DowngradeScheduled</c> → <c>plan-downgrade-scheduled</c> com a data no fuso da empresa;</item>
    /// <item>Grátis imediato com a empresa bloqueada (<c>DowngradeApplied</c> pedido pelo responsável) →
    /// <c>plan-downgrade-scheduled</c> sem data ("agora");</item>
    /// <item><c>DowngradeCanceled</c> → <c>plan-downgrade-canceled</c>.</item>
    /// </list>
    /// Nada para <c>Initial</c>, <c>Renewal</c>, <c>DowngradeApplied</c> do sistema, <c>Blocked</c>, <c>Unblocked</c> e
    /// tentativas recusadas. Sem CPF/CNPJ nem dados de cobrança no payload (FR-029).
    /// </summary>
    private async Task EnqueuePlanEmailAsync(PlanChange change, DateTime? validUntil, bool ownerDowngradeNow)
    {
        EmailType? type = change.Kind switch
        {
            PlanChangeKind.Upgrade or PlanChangeKind.PeriodChange when change.PaymentResult == PaymentResult.Approved
                => EmailType.PlanUpgraded,
            PlanChangeKind.DowngradeScheduled => EmailType.PlanDowngradeScheduled,
            PlanChangeKind.DowngradeApplied when ownerDowngradeNow => EmailType.PlanDowngradeScheduled,
            PlanChangeKind.DowngradeCanceled => EmailType.PlanDowngradeCanceled,
            _ => null
        };
        if (type == null)
            return;

        var company = await RequireCompanyAsync(change.CompanyId);
        var owner = await _userRepository.GetByIdAsync(company.OwnerUserId);
        if (owner == null || string.IsNullOrWhiteSpace(owner.Email))
        {
            _logger.LogWarning("Email {Type} da troca {PlanChangeId} não enfileirado: empresa {CompanyId} sem responsável com email.",
                type, change.PlanChangeId, change.CompanyId);
            return;
        }

        var from = EmailValues.PlanName(change.FromPlan ?? change.ToPlan, change.FromBillingPeriod);
        var to = EmailValues.PlanName(change.ToPlan, change.ToBillingPeriod);
        var values = new Dictionary<string, string>
        {
            ["firstName"] = EmailValues.FirstName(owner.Name),
            ["companyName"] = company.Name
        };
        switch (type.Value)
        {
            case EmailType.PlanUpgraded:
                values["previousPlan"] = from;
                values["newPlan"] = to;
                values["amount"] = EmailValues.Amount(change.AmountCents, change.ToBillingPeriod);
                values["validUntil"] = validUntil == null ? string.Empty : EmailValues.Date(_companyClock, validUntil.Value, company.TimeZone);
                break;
            case EmailType.PlanDowngradeScheduled:
                values["currentPlan"] = from;
                values["newPlan"] = to;
                // Vazio = vale agora (Grátis imediato com a empresa bloqueada).
                values["effectiveDate"] = ownerDowngradeNow || change.EffectiveAt == null
                    ? string.Empty
                    : EmailValues.Date(_companyClock, change.EffectiveAt.Value, company.TimeZone);
                break;
            case EmailType.PlanDowngradeCanceled:
                values["currentPlan"] = from;
                values["canceledPlan"] = to;
                break;
        }

        await _emailOutbox.EnqueueAsync(type.Value, owner.Email, owner.Name, values,
            dedupeKey: $"plan:{change.PlanChangeId}", companyId: change.CompanyId, userId: owner.UserId);
    }

    private async Task<Company> RequireCompanyAsync(long companyId) =>
        await _companyRepository.GetByIdAsync(companyId)
        ?? throw new NotFoundException(AccessContext.COMPANY_NOT_FOUND_MESSAGE);
}
