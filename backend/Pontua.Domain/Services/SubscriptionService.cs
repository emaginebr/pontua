using FluentValidation;
using Microsoft.Extensions.Logging;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Validators;
using Pontua.DTO.Billing;
using Pontua.DTO.Payments;
using Pontua.DTO.Plans;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>
/// Assinatura da empresa (004): catálogo e uso (R-01/R-06), troca de plano pelo responsável (FR-014 a FR-019),
/// virada de período preguiçosa sem job (R-03) e histórico (FR-004). Toda alteração roda numa transação com a linha de
/// <c>company_subscriptions</c> travada (R-04); a cobrança passa por <see cref="IPaymentGatewayAppService"/> (R-08).
/// <para>
/// 005 (R-02/R-03): com o provedor real (Asaas), a troca imediata cria uma assinatura no provedor <b>fora</b> da
/// transação, grava a cobrança <c>Pending</c> numa transação curta e o plano só muda na confirmação
/// (<see cref="ActivateChangeAsync"/>, chamado também pelo <see cref="PaymentEventService"/>); falha ao gravar depois de
/// criar no provedor cancela a assinatura criada (compensação). Com o simulado, o fluxo da 004 continua numa transação
/// só (o simulado não faz rede e confirma ou recusa na hora).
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

    private readonly ISubscriptionRepository<CompanySubscription, PlanChange> _subscriptionRepository;
    private readonly ICompanyRepository<Company> _companyRepository;
    private readonly IUserRepository<User> _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICompanyAccessPolicy _accessPolicy;
    private readonly ICompanyClock _companyClock;
    private readonly IClock _clock;
    private readonly IPaymentGatewayAppService _paymentGateway;
    private readonly IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent> _billingRepository;
    private readonly IValidator<PlanChangeInsertInfo> _changeValidator;
    private readonly IEmailOutbox _emailOutbox;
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
        IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent> billingRepository,
        IValidator<PlanChangeInsertInfo> changeValidator,
        IEmailOutbox emailOutbox,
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
        return await BlockAsync(subscription, open?.PaymentId, deadline);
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

    public async Task<PlanChangeResult> ChangeAsync(long companyId, long userId, PlanChangeInsertInfo info)
    {
        // Acesso antes da validação: quem não é membro recebe 404 sem saber se o corpo era válido.
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        await _changeValidator.EnsureValidAsync(info);

        var target = PlanCatalog.ParsePlan(info.Plan)!.Value;
        var targetPeriod = target == PlanCode.Free ? null : PlanCatalog.ParseBillingPeriod(info.BillingPeriod);
        var method = PaymentMapper.ParseMethod(info.PaymentMethod);

        return IsSimulated
            ? await ChangeInTransactionAsync(companyId, userId, target, targetPeriod, method ?? PaymentMethod.Pix)
            : await ChangeWithProviderAsync(companyId, userId, target, targetPeriod, method);
    }

    /// <summary>
    /// Fluxo da 004 numa transação só: agendamento (qualquer provedor) e troca imediata com o simulado (sem rede).
    /// Com o provedor real, a troca imediata nunca chama o provedor com a trava retida: se a corrida tornou a troca
    /// imediata, responde 409 para o app tentar de novo.
    /// </summary>
    private async Task<PlanChangeResult> ChangeInTransactionAsync(
        long companyId, long userId, PlanCode target, BillingPeriod? targetPeriod, PaymentMethod method)
    {
        string result;
        Attempt? attempt = null;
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
                var company = await RequireCompanyAsync(companyId);
                var request = BuildSubscriptionRequest(companyId, null, target, targetPeriod!.Value, method, company.TimeZone);
                var created = await GatewayErrors.CallAsync(() => _paymentGateway.CreateSubscriptionAsync(request));
                attempt = await RecordAttemptAsync(subscription, target, targetPeriod.Value, method, created, userId, now, toCancel);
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
        if (attempt?.Declined != null)
            throw attempt.Declined;
        return await BuildChangeResultAsync(companyId, result, attempt?.Payment);
    }

    /// <summary>
    /// Troca com o provedor real (plan.md › Fluxos-chave): (1) sem trava: mesmo plano, agendamento ou dados de cobrança
    /// e cliente no provedor; (2) fora de transação: cria a assinatura no provedor (falha → 503, nada gravado);
    /// (3) transação curta com trava: confere a troca, cancela a tentativa pendente anterior e grava a cobrança
    /// (confirmada na hora → aplica); falha → cancela a assinatura criada (compensação); (4) depois do commit: cancela
    /// no provedor as assinaturas substituídas.
    /// </summary>
    private async Task<PlanChangeResult> ChangeWithProviderAsync(
        long companyId, long userId, PlanCode target, BillingPeriod? targetPeriod, PaymentMethod? method)
    {
        var current = await GetCurrentAsync(companyId);
        var samePlan = current.Plan == target && current.BillingPeriod == targetPeriod;
        if (current.IsBlocked)
        {
            // FR-013b: Grátis imediato (sem provedor antes da transação; os cancelamentos vão depois do commit).
            if (target == PlanCode.Free)
                return await ChangeInTransactionAsync(companyId, userId, target, targetPeriod, PaymentMethod.Pix);
            // R-10: paga herdada do simulado, bloqueada → "Pagar" cria a assinatura no plano vigente.
            if (samePlan && NeedsProviderSubscription(current))
                return await PayRenewalWithProviderAsync(companyId, userId, method);
            throw new CompanyBlockedException(isOwner: true);
        }

        if (samePlan)
        {
            if (NeedsProviderSubscription(current) && InRenewalWindow(current, _clock.UtcNow))
                return await PayRenewalWithProviderAsync(companyId, userId, method);
            throw new Exceptions.ValidationException("plan", SAME_PLAN_MESSAGE);
        }

        if (!IsImmediate(current, target, targetPeriod))
            return await ScheduleWithProviderAsync(companyId, userId, current, target, targetPeriod);

        if (method == null)
            throw new Exceptions.ValidationException("paymentMethod", PAYMENT_METHOD_REQUIRED_MESSAGE);

        var company = await RequireCompanyAsync(companyId);
        var customerId = await EnsureCustomerAsync(companyId);
        var request = BuildSubscriptionRequest(companyId, customerId, target, targetPeriod!.Value, method.Value, company.TimeZone);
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

            attempt = await RecordAttemptAsync(subscription, target, targetPeriod.Value, method.Value, created, userId, now, toCancel);
            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            await CompensateAsync(companyId, created.ProviderSubscriptionId);
            throw;
        }

        await CancelAtProviderAsync(toCancel);
        if (attempt.Declined != null)
            throw attempt.Declined;
        return await BuildChangeResultAsync(companyId, ResultOf(attempt.Payment), attempt.Payment);
    }

    /// <summary>
    /// Grava a tentativa de troca (com a assinatura travada): cancela a tentativa pendente anterior (FR-007; só se a nova
    /// não foi recusada), insere a cobrança e, se o provedor já confirmou (simulado/cartão síncrono), aplica como no
    /// webhook. Recusada → histórico com <see cref="PaymentResult.Declined"/> e a exceção a lançar após o commit.
    /// Assinaturas a cancelar no provedor depois do commit vão para <paramref name="toCancel"/>.
    /// </summary>
    private async Task<Attempt> RecordAttemptAsync(
        CompanySubscription subscription, PlanCode target, BillingPeriod targetPeriod, PaymentMethod method,
        GatewaySubscriptionResult created, long userId, DateTime now, List<string> toCancel)
    {
        var first = created.FirstPayment;
        var status = PaymentMapper.ParseStatus(first.Status);
        var amount = PlanCatalog.PriceCents(target, targetPeriod);
        var declined = status is PaymentStatus.Declined or PaymentStatus.Canceled;

        if (!declined)
            toCancel.AddRange(await CancelPendingAttemptsAsync(subscription.CompanyId, REPLACED_REASON, now));

        var payment = await _billingRepository.InsertPaymentAsync(new Payment
        {
            CompanyId = subscription.CompanyId,
            Kind = subscription.Plan == PlanCode.Free ? PaymentKind.Contract : PaymentKind.Change,
            Plan = target,
            BillingPeriod = targetPeriod,
            AmountCents = amount,
            Method = method,
            Status = declined ? PaymentStatus.Declined : PaymentStatus.Pending,
            DueDate = first.DueDate ?? DateOnly.FromDateTime(now),
            ProviderPaymentId = first.ProviderPaymentId,
            ProviderSubscriptionId = created.ProviderSubscriptionId,
            InvoiceUrl = first.InvoiceUrl,
            BankSlipUrl = first.BankSlipUrl,
            FailureReason = declined ? first.FailureReason ?? PAYMENT_DECLINED_MESSAGE : null,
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
                amount, PaymentResult.Declined, first.ProviderPaymentId, userId, now, paymentId: payment.PaymentId);
            toCancel.Add(created.ProviderSubscriptionId);
            _logger.LogInformation("Pagamento recusado na troca da empresa {CompanyId} para {Plan}/{Period} pelo usuário {UserId} ({PaymentId}).",
                subscription.CompanyId, target, targetPeriod, userId, payment.PaymentId);
            return new Attempt(payment, new PlanLimitException(PlanLimitException.PAYMENT_DECLINED, PAYMENT_DECLINED_MESSAGE));
        }

        if (status == PaymentStatus.Confirmed)
            await ActivateChangeAsync(subscription, payment, now);
        else
        {
            _logger.LogInformation("Cobrança {PaymentId} ({Method}) aguardando pagamento: empresa {CompanyId} → {Plan}/{Period}, usuário {UserId}.",
                payment.PaymentId, method, subscription.CompanyId, target, targetPeriod, userId);
        }

        return new Attempt(payment, null);
    }

    public async Task ActivateChangeAsync(CompanySubscription subscription, Payment payment, DateTime at)
    {
        var wasBlocked = subscription.IsBlocked;
        var kind = payment.Plan == subscription.Plan ? PlanChangeKind.PeriodChange : PlanChangeKind.Upgrade;
        var (fromPlan, fromPeriod) = (subscription.Plan, subscription.BillingPeriod);
        var previous = subscription.ProviderSubscriptionId;

        // Um upgrade cancela a troca agendada (FR-017a) e a vigência recomeça na confirmação (FR-016, US1 cenário 6).
        subscription.ClearScheduledChange();
        subscription.StartPeriod(payment.Plan, payment.BillingPeriod, at);
        subscription.PaymentMethod = payment.Method;
        subscription.ProviderSubscriptionId = payment.ProviderSubscriptionId;
        subscription.UpdatedAt = at;
        await _subscriptionRepository.UpdateAsync(subscription);

        payment.Status = PaymentStatus.Confirmed;
        payment.ConfirmedAt = at;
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

        // Depois do commit: cancela a assinatura antiga e alinha o ciclo da nova ao fim da vigência (decisão 6).
        if (previous != null && previous != payment.ProviderSubscriptionId)
            _unitOfWork.AfterCommit(() => _paymentGateway.CancelSubscriptionAsync(previous));
        await AlignNextDueDateAfterCommitAsync(subscription);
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
            if (!string.IsNullOrEmpty(pending.ProviderSubscriptionId))
                toCancel.Add(pending.ProviderSubscriptionId);
            _logger.LogInformation("Tentativa de troca {PaymentId} da empresa {CompanyId} cancelada: {Reason}",
                pending.PaymentId, companyId, reason);
        }

        return toCancel;
    }

    /// <summary>
    /// Cliente da empresa no provedor (FR-002): reaproveita o já criado; senão exige os dados de cobrança
    /// (<c>billing_profile_required</c>), cria/reaproveita no provedor e grava o id. Chamado fora de transação.
    /// </summary>
    private async Task<string> EnsureCustomerAsync(long companyId)
    {
        var profile = await _billingRepository.GetProfileAsync(companyId) ?? throw new BillingProfileRequiredException();
        if (!string.IsNullOrEmpty(profile.AsaasCustomerId))
            return profile.AsaasCustomerId;

        var customerId = await GatewayErrors.CallAsync(() => _paymentGateway.EnsureCustomerAsync(BillingService.ToCustomerRequest(profile)));
        profile.AsaasCustomerId = customerId;
        profile.UpdatedAt = _clock.UtcNow;
        await _billingRepository.UpdateProfileAsync(profile);
        _logger.LogInformation("Empresa {CompanyId} ligada ao cliente {CustomerId} no provedor de pagamento.", companyId, customerId);
        return customerId;
    }

    private GatewaySubscriptionRequest BuildSubscriptionRequest(
        long companyId, string? customerId, PlanCode plan, BillingPeriod period, PaymentMethod method, string timeZone)
    {
        var today = _companyClock.TodayLocal(timeZone);
        return new GatewaySubscriptionRequest
        {
            CompanyId = companyId,
            CustomerId = customerId,
            Plan = PlanCatalog.CodeOf(plan),
            BillingPeriod = PlanCatalog.CodeOf(period)!,
            AmountCents = PlanCatalog.PriceCents(plan, period),
            Method = PaymentMapper.CodeOf(method),
            NextDueDate = PaymentMapper.FirstDueDate(method, today),
            Description = $"Pontua — plano {PlanCatalog.Get(plan).Name} {(period == BillingPeriod.Yearly ? "anual" : "mensal")}"
        };
    }

    /// <summary>Compensação: a assinatura criada no provedor não foi gravada no Pontua — cancela (melhor esforço).</summary>
    private async Task CompensateAsync(long companyId, string providerSubscriptionId)
    {
        try
        {
            await _paymentGateway.CancelSubscriptionAsync(providerSubscriptionId);
            _logger.LogWarning("Assinatura {SubscriptionId} da empresa {CompanyId} cancelada no provedor (compensação).",
                providerSubscriptionId, companyId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Falha ao cancelar a assinatura órfã {SubscriptionId} da empresa {CompanyId} no provedor.",
                providerSubscriptionId, companyId);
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
                _logger.LogWarning(ex, "Falha ao cancelar a assinatura {SubscriptionId} no provedor de pagamento.", id);
            }
        }
    }

    private async Task<PlanChangeResult> BuildChangeResultAsync(long companyId, string result, Payment? payment)
    {
        var overview = await BuildOverviewAsync(companyId, canManage: true);
        PaymentInfo? paymentInfo = null;
        if (result == PlanCodes.RESULT_PENDING && payment != null)
        {
            var company = await RequireCompanyAsync(companyId);
            paymentInfo = PaymentMapper.ToInfo(payment, _companyClock, company.TimeZone);
        }

        return new PlanChangeResult { Result = result, Payment = paymentInfo, Overview = overview };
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

    private sealed record Attempt(Payment Payment, PlanLimitException? Declined);

    public async Task CancelScheduledAsync(long companyId, long userId)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);

        // R-03: desfaz no provedor (valor/ciclo do plano atual, sem data final) antes de gravar; falha → 503.
        var current = await GetCurrentAsync(companyId);
        var providerSubscription = IsSimulated || !current.HasScheduledChange ? null : RealProviderSubscription(current);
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
        var billingProfileComplete = false;
        if (canManage)
        {
            var open = await _billingRepository.GetOpenPaymentAsync(companyId);
            pendingPayment = open == null ? null : PaymentMapper.ToInfo(open, _companyClock, company.TimeZone);
            billingProfileComplete = await _billingRepository.HasProfileAsync(companyId);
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
                ScheduledChange = ToScheduledInfo(subscription, company.TimeZone)
            },
            Usage = ToUsageInfo(usage),
            Limits = ToLimitsInfo(limits),
            OverLimit = PlanCatalog.IsOverLimit(PlanCatalog.Get(subscription.Plan), usage),
            CanManage = canManage,
            PendingPayment = pendingPayment,
            BillingProfileComplete = billingProfileComplete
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
