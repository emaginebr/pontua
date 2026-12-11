using Microsoft.Extensions.Logging;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Models;
using Pontua.DTO.Billing;
using Pontua.DTO.Payments;
using Pontua.DTO.Plans;

namespace Pontua.Domain.Services;

/// <summary>
/// 005 — renovação pela assinatura recorrente (US2, R-03, R-10) e bloqueio por falta de pagamento (US3, R-06). Toda
/// chamada ao provedor feita com a assinatura travada é adiada para depois do commit (<c>IUnitOfWork.AfterCommit</c>);
/// as que decidem se a operação acontece (agendamento, troca do meio, R-10) são feitas antes da transação, com
/// compensação.
/// </summary>
public partial class SubscriptionService
{
    /// <summary>Janela em que a paga herdada do simulado (R-10) já mostra "Pagamento pendente".</summary>
    public static readonly TimeSpan RENEWAL_WINDOW = TimeSpan.FromDays(7);

    public const string FREE_HAS_NO_PAYMENT_MESSAGE = "O plano Grátis não tem cobrança.";
    public const string SCHEDULED_FREE_RENEWAL_REASON = "Cancelada: a empresa vai para o plano Grátis no fim da vigência.";
    public const string BLOCKED_FREE_RENEWAL_REASON = "Cancelada na mudança para o plano Grátis.";
    public const string CHANGE_REPLACED_RENEWAL_REASON = "Cancelada: a empresa contratou outro plano.";

    // ---------- Leituras de bloqueio ----------

    public async Task<DateTime?> GetBlockedAtAsync(long companyId)
    {
        var current = await _subscriptionRepository.GetAsync(companyId);
        if (current == null)
            return null;
        if (!NeedsTurnover(current, _clock.UtcNow))
            return current.BlockedAt;
        // Vigência vencida e ainda não bloqueada: a virada preguiçosa decide (pode bloquear agora).
        return (await GetCurrentAsync(companyId)).BlockedAt;
    }

    // ---------- Renovação ----------

    /// <summary>Plano e periodicidade da próxima renovação: o downgrade agendado para plano pago, ou o vigente (R-03).</summary>
    public static (PlanCode Plan, BillingPeriod Period) RenewalTarget(CompanySubscription subscription) =>
        subscription.ScheduledPlan is { } scheduled && scheduled != PlanCode.Free
            ? (scheduled, subscription.ScheduledBillingPeriod ?? subscription.BillingPeriod!.Value)
            : (subscription.Plan, subscription.BillingPeriod!.Value);

    public async Task<bool> ApplyRenewalAsync(CompanySubscription subscription, Payment payment, DateTime at)
    {
        // 008 (R-04): ponto único — só quem marca applied_at aplica a vigência.
        if (!await _billingRepository.TryMarkAppliedAsync(payment.PaymentId, at))
        {
            _logger.LogInformation("Renovação {PaymentId} da empresa {CompanyId} já aplicada: sem efeito.", payment.PaymentId, payment.CompanyId);
            return false;
        }

        // Pagamento atrasado não estende a vigência: começa no fim da anterior (Assumptions).
        var start = payment.PeriodStart ?? subscription.CurrentPeriodEnd ?? at;
        var downgrade = payment.Plan != subscription.Plan || payment.BillingPeriod != subscription.BillingPeriod;
        var kind = downgrade ? PlanChangeKind.DowngradeApplied : PlanChangeKind.Renewal;
        var (fromPlan, fromPeriod) = (subscription.Plan, subscription.BillingPeriod);

        if (downgrade)
            subscription.ClearScheduledChange();
        subscription.StartPeriod(payment.Plan, payment.BillingPeriod, start);
        subscription.PaymentMethod = payment.Method;
        subscription.UpdatedAt = at;
        await _subscriptionRepository.UpdateAsync(subscription);

        payment.Status = PaymentStatus.Confirmed;
        payment.ConfirmedAt ??= at;
        payment.AppliedAt ??= at;
        payment.PeriodStart = start;
        payment.PeriodEnd = subscription.CurrentPeriodEnd;
        payment.FailureReason = null;
        payment.UpdatedAt = at;
        await _billingRepository.UpdatePaymentAsync(payment);

        await RecordAsync(subscription.CompanyId, kind, fromPlan, fromPeriod, payment.Plan, payment.BillingPeriod,
            payment.AmountCents, PaymentResult.Approved, payment.ProviderPaymentId, payment.CreatedByUserId, at,
            paymentId: payment.PaymentId);
        _logger.LogInformation("Renovação {PaymentId} aplicada na empresa {CompanyId}: {Plan}/{Period} até {PeriodEnd} ({Kind}).",
            payment.PaymentId, subscription.CompanyId, payment.Plan, payment.BillingPeriod, subscription.CurrentPeriodEnd, kind);

        if (subscription.IsBlocked)
            await UnblockAsync(subscription, at);
        await AlignNextDueDateAfterCommitAsync(subscription);
        return true;
    }

    /// <summary>Simulado: cobra na hora o próximo período (004) e grava a cobrança <c>renewal</c> (aprovada fica pendente até aplicar).</summary>
    private async Task<Payment> ChargeSimulatedRenewalAsync(CompanySubscription subscription, long? userId, DateTime at)
    {
        var (plan, period) = RenewalTarget(subscription);
        var start = subscription.CurrentPeriodEnd!.Value;
        var amount = PlanCatalog.PriceCents(plan, period);
        var method = subscription.PaymentMethod ?? PaymentMethod.Pix;
        var charged = await _paymentGateway.ChargeRenewalAsync(new GatewaySubscriptionRequest
        {
            CompanyId = subscription.CompanyId,
            Plan = PlanCatalog.CodeOf(plan),
            BillingPeriod = PlanCatalog.CodeOf(period)!,
            AmountCents = amount,
            Method = PaymentMapper.CodeOf(method),
            NextDueDate = DateOnly.FromDateTime(start)
        }) ?? throw new InvalidOperationException("O provedor de pagamento não cobra renovação na virada (R-03).");

        var approved = PaymentMapper.ParseStatus(charged.Status) == PaymentStatus.Confirmed;
        return await _billingRepository.InsertPaymentAsync(new Payment
        {
            CompanyId = subscription.CompanyId,
            Kind = PaymentKind.Renewal,
            Plan = plan,
            BillingPeriod = period,
            ListAmountCents = amount,
            AmountCents = amount,
            Method = method,
            Status = approved ? PaymentStatus.Pending : PaymentStatus.Declined,
            DueDate = charged.DueDate ?? DateOnly.FromDateTime(start),
            ProviderPaymentId = charged.ProviderPaymentId,
            PeriodStart = start,
            PeriodEnd = start.AddMonths((int)period),
            FailureReason = approved ? null : charged.FailureReason ?? PAYMENT_DECLINED_MESSAGE,
            CreatedByUserId = userId,
            CreatedAt = at,
            UpdatedAt = at
        });
    }

    /// <summary>Renovação recusada no histórico (004: <c>Renewal</c> ou <c>DowngradeApplied</c> com <c>Declined</c>).</summary>
    private Task<PlanChange> RecordDeclinedRenewalAsync(CompanySubscription subscription, Payment payment, DateTime at)
    {
        var kind = payment.Plan != subscription.Plan || payment.BillingPeriod != subscription.BillingPeriod
            ? PlanChangeKind.DowngradeApplied
            : PlanChangeKind.Renewal;
        return RecordAsync(subscription.CompanyId, kind, subscription.Plan, subscription.BillingPeriod, payment.Plan,
            payment.BillingPeriod, payment.AmountCents, PaymentResult.Declined, payment.ProviderPaymentId,
            payment.CreatedByUserId, at, paymentId: payment.PaymentId);
    }

    /// <summary>
    /// Grátis agendado chegando ao fim da vigência (FR-009/FR-019): aplica sem cobrança; com o provedor real, cancela a
    /// assinatura e as renovações abertas no provedor depois do commit (FR-011).
    /// </summary>
    private async Task ApplyScheduledFreeAsync(CompanySubscription subscription, DateTime end)
    {
        var (fromPlan, fromPeriod) = (subscription.Plan, subscription.BillingPeriod);
        var previous = IsSimulated ? null : RealProviderSubscription(subscription);

        subscription.ClearScheduledChange();
        subscription.StartPeriod(PlanCode.Free, null, end);
        subscription.ProviderSubscriptionId = null;
        subscription.PaymentMethod = null;
        await RecordAsync(subscription.CompanyId, PlanChangeKind.DowngradeApplied, fromPlan, fromPeriod,
            PlanCode.Free, null, 0, PaymentResult.NotApplicable, null, null, end);

        if (!IsSimulated)
            await CancelOpenRenewalsAsync(subscription.CompanyId, SCHEDULED_FREE_RENEWAL_REASON, end);
        CancelProviderSubscriptionLater(subscription, previous, end);
    }

    /// <summary>
    /// Cancela no provedor a assinatura que deixou de valer (Grátis): depois do commit, em melhor esforço. Com o
    /// pagamento desligado (008, R-07) não há como chamar o provedor: guarda o id e marca
    /// <c>provider_cancel_pending_at</c>; a rodada frequente da conciliação cancela quando a chave voltar.
    /// </summary>
    private void CancelProviderSubscriptionLater(CompanySubscription subscription, string? previous, DateTime at)
    {
        if (previous == null)
            return;
        if (_paymentGateway.Mode == GatewayCodes.MODE_DISABLED)
        {
            subscription.ProviderSubscriptionId = previous;
            subscription.ProviderCancelPendingAt = at;
            _logger.LogWarning("Pagamento desligado: cancelamento da assinatura da empresa {CompanyId} no provedor fica pendente.",
                subscription.CompanyId);
            return;
        }

        _unitOfWork.AfterCommit(() => _paymentGateway.CancelSubscriptionAsync(previous));
    }

    /// <summary>
    /// Marca como canceladas as renovações abertas (opcionalmente só as de vigência a partir de
    /// <paramref name="startingFrom"/>) e, com o provedor real, cancela cada uma no provedor depois do commit.
    /// </summary>
    private async Task CancelOpenRenewalsAsync(long companyId, string reason, DateTime now, DateTime? startingFrom = null)
    {
        foreach (var renewal in await _billingRepository.ListOpenRenewalsAsync(companyId))
        {
            if (startingFrom != null && renewal.PeriodStart != null && renewal.PeriodStart < startingFrom)
                continue;
            renewal.Status = PaymentStatus.Canceled;
            renewal.CanceledAt = now;
            renewal.FailureReason = reason;
            renewal.UpdatedAt = now;
            await _billingRepository.UpdatePaymentAsync(renewal);
            await _savedCards.ForgetIfSavedByAsync(renewal); // R-10
            var providerPaymentId = renewal.ProviderPaymentId;
            // R-07: desligado → a cobrança cai junto com a assinatura no cancelamento pendente.
            if (!IsSimulated && !PaymentsDisabled && IsRealProviderId(providerPaymentId))
                _unitOfWork.AfterCommit(() => _paymentGateway.CancelPaymentAsync(providerPaymentId!));
            _logger.LogInformation("Renovação {PaymentId} da empresa {CompanyId} cancelada: {Reason}", renewal.PaymentId, companyId, reason);
        }
    }

    /// <summary>
    /// Decisão 6 (alinhamento do ciclo): depois de uma vigência nova, o próximo vencimento da assinatura no provedor passa
    /// a ser o fim da vigência no Pontua (dia local da empresa) — o boleto pago dias depois do vencimento ou a R-10
    /// criada com vencimento hoje deixariam o ciclo do provedor defasado. 008 (FR-027): com crédito proporcional na 1ª
    /// cobrança, a mesma chamada volta o valor ao preço cheio (<c>updatePendingPayments</c>). Depois do commit, em melhor
    /// esforço (a rotina diária corrige).
    /// </summary>
    private async Task AlignNextDueDateAfterCommitAsync(CompanySubscription subscription)
    {
        var providerSubscription = IsSimulated ? null : RealProviderSubscription(subscription);
        if (providerSubscription == null || subscription.CurrentPeriodEnd == null)
            return;
        var company = await RequireCompanyAsync(subscription.CompanyId);
        var nextDue = _companyClock.LocalDate(subscription.CurrentPeriodEnd.Value, company.TimeZone);
        var fullAmount = subscription.FullAmountCents;
        _unitOfWork.AfterCommit(() => _paymentGateway.UpdateSubscriptionAsync(providerSubscription,
            new GatewaySubscriptionUpdate
            {
                NextDueDate = nextDue,
                AmountCents = fullAmount,
                UpdatePendingPayments = fullAmount != null
            }));
    }

    // ---------- Bloqueio (R-06) ----------

    public async Task<bool> BlockAsync(CompanySubscription subscription, long? paymentId, DateTime at)
    {
        if (subscription.Plan == PlanCode.Free || subscription.IsBlocked)
            return false;

        subscription.BlockedAt = at;
        subscription.BlockedPaymentId = paymentId;
        subscription.UpdatedAt = _clock.UtcNow;
        await _subscriptionRepository.UpdateAsync(subscription);
        await RecordAsync(subscription.CompanyId, PlanChangeKind.Blocked, subscription.Plan, subscription.BillingPeriod,
            subscription.Plan, subscription.BillingPeriod, 0, PaymentResult.NotApplicable, null, null, at, paymentId: paymentId);
        _logger.LogWarning("Empresa {CompanyId} bloqueada por falta de pagamento desde {BlockedAt} (cobrança {PaymentId}).",
            subscription.CompanyId, at, paymentId);
        return true;
    }

    private async Task UnblockAsync(CompanySubscription subscription, DateTime at)
    {
        var paymentId = subscription.BlockedPaymentId;
        subscription.BlockedAt = null;
        subscription.BlockedPaymentId = null;
        subscription.UpdatedAt = at;
        await _subscriptionRepository.UpdateAsync(subscription);
        await RecordAsync(subscription.CompanyId, PlanChangeKind.Unblocked, subscription.Plan, subscription.BillingPeriod,
            subscription.Plan, subscription.BillingPeriod, 0, PaymentResult.NotApplicable, null, null, at, paymentId: paymentId);
        _logger.LogInformation("Empresa {CompanyId} desbloqueada.", subscription.CompanyId);
    }

    /// <summary>
    /// Troca com a empresa bloqueada (FR-013b, data-model › Regras): Grátis → imediato se couber (senão gap); mesmo
    /// plano no simulado → cobra a renovação agora; qualquer outro destino → <c>company_blocked</c>.
    /// </summary>
    private async Task<(string Result, Attempt? Attempt)> ChangeWhileBlockedAsync(
        CompanySubscription subscription, PlanCode target, BillingPeriod? targetPeriod, long userId, DateTime now)
    {
        if (target == PlanCode.Free)
        {
            await ApplyFreeWhileBlockedAsync(subscription, userId, now);
            return (PlanCodes.RESULT_APPLIED, null);
        }

        if (IsSimulated && subscription.Plan == target && subscription.BillingPeriod == targetPeriod)
        {
            var payment = await ChargeSimulatedRenewalAsync(subscription, userId, now);
            if (payment.Status == PaymentStatus.Declined)
            {
                await RecordDeclinedRenewalAsync(subscription, payment, now);
                return (PlanCodes.RESULT_APPLIED, new Attempt(payment, true));
            }

            await ApplyRenewalAsync(subscription, payment, now);
            await EnsureCurrentAsync(subscription, now);
            return (PlanCodes.RESULT_APPLIED, new Attempt(payment, false));
        }

        throw new CompanyBlockedException(isOwner: true);
    }

    /// <summary>
    /// Bloqueada e dentro dos limites do Grátis (FR-013b): Grátis já, encerra a assinatura e as cobranças vencidas no
    /// provedor (depois do commit) e desbloqueia (<c>DowngradeApplied</c> + <c>Unblocked</c>). Fora dos limites → gap.
    /// </summary>
    private async Task ApplyFreeWhileBlockedAsync(CompanySubscription subscription, long userId, DateTime now)
    {
        var gap = PlanCatalog.Gap(PlanCatalog.Free, await GetUsageAsync(subscription.CompanyId));
        if (!gap.Fits)
            throw new PlanLimitException(PlanLimitException.PLAN_DOWNGRADE_BLOCKED,
                DowngradeBlockedMessage(gap, PlanCatalog.Free.Name), gap);

        var (fromPlan, fromPeriod) = (subscription.Plan, subscription.BillingPeriod);
        var previous = IsSimulated ? null : RealProviderSubscription(subscription);
        await CancelOpenRenewalsAsync(subscription.CompanyId, BLOCKED_FREE_RENEWAL_REASON, now);

        subscription.ClearScheduledChange();
        subscription.StartPeriod(PlanCode.Free, null, now);
        subscription.ProviderSubscriptionId = null;
        subscription.PaymentMethod = null;
        subscription.UpdatedAt = now;
        await _subscriptionRepository.UpdateAsync(subscription);
        // 007 (R-10): ação do responsável → email de downgrade "vale a partir de agora".
        await RecordAsync(subscription.CompanyId, PlanChangeKind.DowngradeApplied, fromPlan, fromPeriod,
            PlanCode.Free, null, 0, PaymentResult.NotApplicable, null, userId, now, ownerDowngradeNow: true);
        await UnblockAsync(subscription, now);

        CancelProviderSubscriptionLater(subscription, previous, now);
        await _subscriptionRepository.UpdateAsync(subscription);
        _logger.LogInformation("Empresa bloqueada {CompanyId} foi para o Grátis pelo usuário {UserId}.", subscription.CompanyId, userId);
    }

    /// <summary>Data-limite do bloqueio preguiçoso: fim do dia seguinte ao do vencimento, no fuso da empresa (R-06).</summary>
    public DateTime BlockDeadline(DateTime periodEnd, string timeZone) =>
        _companyClock.ToUtc(_companyClock.LocalDate(periodEnd, timeZone).AddDays(2), TimeOnly.MinValue, timeZone);

    /// <summary>A leitura precisa travar e aplicar a virada: vigência vencida de empresa não bloqueada.</summary>
    private static bool NeedsTurnover(CompanySubscription subscription, DateTime utcNow) =>
        subscription.IsDue(utcNow) && !subscription.IsBlocked;

    // ---------- R-10: pagas herdadas do simulado ----------

    /// <summary>Plano pago sem assinatura real no provedor (nula ou <c>sim-…</c>), com o provedor real ativo (R-10).</summary>
    private bool NeedsProviderSubscription(CompanySubscription subscription) =>
        !IsSimulated && subscription.Plan != PlanCode.Free && RealProviderSubscription(subscription) == null;

    /// <summary>Assinatura ativa no provedor: real e sem cancelamento pendente (R-07).</summary>
    private static string? ActiveProviderSubscription(CompanySubscription subscription) =>
        subscription.ProviderCancelPendingAt == null ? RealProviderSubscription(subscription) : null;

    private static bool InRenewalWindow(CompanySubscription subscription, DateTime utcNow) =>
        subscription.CurrentPeriodEnd != null && subscription.CurrentPeriodEnd.Value - RENEWAL_WINDOW <= utcNow;

    private static string? RealProviderSubscription(CompanySubscription subscription) =>
        IsRealProviderId(subscription.ProviderSubscriptionId) ? subscription.ProviderSubscriptionId : null;

    private static bool IsRealProviderId(string? id) =>
        !string.IsNullOrEmpty(id) && !id.StartsWith("sim-", StringComparison.Ordinal);

    /// <summary>
    /// "Pagar" da paga herdada (R-10): cria a assinatura no plano da renovação com o 1º vencimento no fim da vigência
    /// (ou hoje, se já passou — decisão 6) e grava a cobrança <c>renewal</c> da vigência seguinte. Mesmo fluxo da
    /// contratação: provedor fora da transação, gravação curta com trava, compensação.
    /// </summary>
    private async Task<PaymentCheckoutResult> PayRenewalWithProviderAsync(long companyId, long userId, PaymentInsertInfo? paymentInfo)
    {
        var method = PaymentMapper.ParseMethod(paymentInfo?.Method);
        if (method == null || paymentInfo == null)
            throw new Exceptions.ValidationException("paymentMethod", PAYMENT_METHOD_REQUIRED_MESSAGE);
        EnsurePaymentsEnabled(); // R-07
        await ValidatePaymentAsync(paymentInfo, "payment");

        var company = await RequireCompanyAsync(companyId);
        var customerId = await EnsureCustomerAsync(companyId);
        var current = await GetCurrentAsync(companyId);
        var (plan, period) = RenewalTarget(current);
        var request = BuildSubscriptionRequest(companyId, customerId, plan, period, method.Value, company.TimeZone);
        var periodEndDate = _companyClock.LocalDate(current.CurrentPeriodEnd!.Value, company.TimeZone);
        if (periodEndDate > request.NextDueDate)
            request.NextDueDate = periodEndDate;
        PreparedCard? prepared = null;
        if (method == PaymentMethod.CreditCard)
        {
            prepared = await PrepareCardAsync(companyId, paymentInfo, customerId); // R-10
            request.Card = prepared.Card;
        }
        var created = await GatewayErrors.CallAsync(() => _paymentGateway.CreateSubscriptionAsync(request));
        // Dados do cartão rejeitados (não é recusa): nada criado no provedor, nada gravado.
        if (created.Outcome == GatewayCardOutcome.Invalid)
            throw new CardInvalidException();

        Payment payment;
        var declined = false;
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var now = _clock.UtcNow;
            var subscription = await LockCurrentAsync(companyId);
            if (!NeedsProviderSubscription(subscription) || RenewalTarget(subscription) != (plan, period))
                throw new ConflictException(PLAN_CHANGED_MESSAGE);

            var first = created.FirstPayment;
            var status = PaymentMapper.ParseStatus(first.Status);
            declined = status is PaymentStatus.Declined or PaymentStatus.Canceled || created.Outcome == GatewayCardOutcome.Refused;
            var start = subscription.CurrentPeriodEnd!.Value;
            payment = await _billingRepository.InsertPaymentAsync(new Payment
            {
                CompanyId = companyId,
                Kind = PaymentKind.Renewal,
                Plan = plan,
                BillingPeriod = period,
                ListAmountCents = PlanCatalog.PriceCents(plan, period),
                AmountCents = PlanCatalog.PriceCents(plan, period),
                Method = method.Value,
                Status = declined ? PaymentStatus.Declined : PaymentStatus.Pending,
                DueDate = first.DueDate ?? request.NextDueDate,
                ProviderPaymentId = string.IsNullOrEmpty(first.ProviderPaymentId) ? null : first.ProviderPaymentId,
                ProviderSubscriptionId = string.IsNullOrEmpty(created.ProviderSubscriptionId) ? null : created.ProviderSubscriptionId,
                CardBrand = method == PaymentMethod.CreditCard ? first.CardBrand ?? prepared?.Brand : null,
                CardLast4 = method == PaymentMethod.CreditCard ? first.CardLast4 ?? prepared?.Last4 : null,
                PaidWithSavedCard = prepared?.UsesSavedCard == true,
                FailureReason = declined ? (method == PaymentMethod.CreditCard ? CARD_REFUSED_REASON : PAYMENT_DECLINED_MESSAGE) : null,
                LastSyncedAt = now,
                CreatedByUserId = userId,
                CanceledAt = declined ? now : null,
                CreatedAt = now,
                UpdatedAt = now
            });

            if (declined)
            {
                await RecordDeclinedRenewalAsync(subscription, payment, now);
                var orphan = created.ProviderSubscriptionId;
                if (!string.IsNullOrEmpty(orphan))
                    _unitOfWork.AfterCommit(() => _paymentGateway.CancelSubscriptionAsync(orphan));
            }
            else
            {
                // A assinatura nova passa a ser a da empresa: as renovações seguintes chegam por ela.
                subscription.ProviderSubscriptionId = created.ProviderSubscriptionId;
                subscription.PaymentMethod = method.Value;
                subscription.CardBrand = payment.CardBrand;
                subscription.CardLast4 = payment.CardLast4;
                subscription.UpdatedAt = now;
                await _subscriptionRepository.UpdateAsync(subscription);
                if (status == PaymentStatus.Confirmed)
                {
                    if (start <= now)
                        await ApplyRenewalAsync(subscription, payment, now);
                    else
                        await ConfirmPrepaidAsync(payment, now);
                }
            }

            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            await CompensateAsync(companyId, created.ProviderSubscriptionId,
                created.Outcome == GatewayCardOutcome.Approved ? created.FirstPayment.ProviderPaymentId : null);
            throw;
        }

        if (declined)
            throw new PaymentRefusedException(await DetailAsync(companyId, payment), prepared?.UsesSavedCard == true);
        _logger.LogInformation("Renovação {PaymentId} da paga herdada (R-10) criada na empresa {CompanyId} pelo usuário {UserId}.",
            payment.PaymentId, companyId, userId);
        var cardSaved = prepared == null ? null : await _savedCards.SaveAsync(companyId, userId, prepared, payment.PaymentId);
        return await BuildChangeResultAsync(companyId, ResultOf(payment), payment, cardSaved);
    }

    /// <summary>Renovação paga antes do fim da vigência: fica confirmada e é aplicada na virada.</summary>
    public async Task ConfirmPrepaidAsync(Payment payment, DateTime at)
    {
        payment.Status = PaymentStatus.Confirmed;
        payment.ConfirmedAt = at;
        payment.FailureReason = null;
        payment.UpdatedAt = at;
        await _billingRepository.UpdatePaymentAsync(payment);
    }

    // ---------- Agendamento sincronizado com o provedor (R-03) ----------

    /// <summary>
    /// Downgrade com o provedor real: confere o gap (004) antes de mexer no provedor; ajusta a assinatura (valor/ciclo
    /// do destino pago, ou <c>endDate</c> no Grátis) fora da transação — falha → 503, nada agendado; depois grava o
    /// agendamento; se a gravação falhar, restaura a assinatura (compensação).
    /// </summary>
    private async Task<PaymentCheckoutResult> ScheduleWithProviderAsync(
        long companyId, long userId, CompanySubscription current, PlanCode target, BillingPeriod? targetPeriod)
    {
        var destination = PlanCatalog.Get(target);
        var gap = PlanCatalog.Gap(destination, await GetUsageAsync(companyId));
        if (!gap.Fits)
            throw new PlanLimitException(PlanLimitException.PLAN_DOWNGRADE_BLOCKED, DowngradeBlockedMessage(gap, destination.Name), gap);

        // R-07: pagamento desligado → agenda só no Pontua; a rotina diária realinha o valor/fim quando a chave voltar.
        var providerSubscription = PaymentsDisabled ? null : RealProviderSubscription(current);
        if (providerSubscription != null)
        {
            var company = await RequireCompanyAsync(companyId);
            await GatewayErrors.CallAsync(() => _paymentGateway.UpdateSubscriptionAsync(providerSubscription,
                ProviderState(current.Plan, current.BillingPeriod, target, targetPeriod, current.CurrentPeriodEnd, company.TimeZone)));
        }

        try
        {
            return await ChangeInTransactionAsync(companyId, userId, target, targetPeriod,
                new PaymentInsertInfo { Method = PaymentInsertInfo.METHOD_PIX });
        }
        catch
        {
            if (providerSubscription != null)
                await RestoreProviderStateAsync(providerSubscription, current);
            throw;
        }
    }

    /// <summary>
    /// Estado da assinatura no provedor para o plano vigente e o agendamento (R-03): destino pago → valor e ciclo do
    /// destino (as cobranças a partir do próximo vencimento já saem nele), sem data final; Grátis → valor e ciclo atuais
    /// com <c>endDate</c> = fim da vigência; sem agendamento → valor e ciclo atuais, sem data final.
    /// </summary>
    private GatewaySubscriptionUpdate ProviderState(
        PlanCode plan, BillingPeriod? period, PlanCode? scheduledPlan, BillingPeriod? scheduledPeriod, DateTime? periodEnd, string timeZone)
    {
        if (scheduledPlan == PlanCode.Free)
            return new GatewaySubscriptionUpdate
            {
                AmountCents = PlanCatalog.PriceCents(plan, period),
                BillingPeriod = PlanCatalog.CodeOf(period),
                EndDate = periodEnd == null ? null : _companyClock.LocalDate(periodEnd.Value, timeZone)
            };

        var (targetPlan, targetPeriod) = scheduledPlan is { } scheduled ? (scheduled, scheduledPeriod ?? period) : (plan, period);
        return new GatewaySubscriptionUpdate
        {
            AmountCents = PlanCatalog.PriceCents(targetPlan, targetPeriod),
            BillingPeriod = PlanCatalog.CodeOf(targetPeriod),
            ClearEndDate = true
        };
    }

    /// <summary>Compensação: devolve a assinatura no provedor ao estado anterior (melhor esforço).</summary>
    private async Task RestoreProviderStateAsync(string providerSubscriptionId, CompanySubscription previous)
    {
        try
        {
            var company = await RequireCompanyAsync(previous.CompanyId);
            await _paymentGateway.UpdateSubscriptionAsync(providerSubscriptionId, ProviderState(previous.Plan, previous.BillingPeriod,
                previous.ScheduledPlan, previous.ScheduledBillingPeriod, previous.CurrentPeriodEnd, company.TimeZone));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Falha ao restaurar a assinatura {SubscriptionId} da empresa {CompanyId} no provedor.",
                providerSubscriptionId, previous.CompanyId);
        }
    }

    // ---------- Meio das renovações (FR-004; 008 R-01: troca do cartão) ----------

    public async Task ChangePaymentMethodAsync(long companyId, long userId, PaymentMethodInsertInfo info)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        var field = string.IsNullOrWhiteSpace(info.Method) ? "paymentMethod" : "method";
        var method = PaymentMapper.ParseMethod(info.EffectiveMethod) ?? throw new Exceptions.ValidationException(field,
            string.IsNullOrWhiteSpace(info.EffectiveMethod)
                ? PAYMENT_METHOD_REQUIRED_MESSAGE
                : Validators.PlanChangeInsertInfoValidator.PAYMENT_METHOD_INVALID_MESSAGE);
        info.Method = PaymentMapper.CodeOf(method);
        if (method == PaymentMethod.CreditCard)
            await ValidatePaymentAsync(info, null);

        var current = await GetCurrentAsync(companyId);
        if (current.Plan == PlanCode.Free)
            throw new BusinessRuleException(FREE_HAS_NO_PAYMENT_MESSAGE);

        // R-07: pagamento desligado → 503 antes de qualquer mudança.
        EnsurePaymentsEnabled();
        var providerSubscription = IsSimulated ? null : RealProviderSubscription(current);
        string? cardBrand = null, cardLast4 = null;
        if (method == PaymentMethod.CreditCard)
        {
            // R-01: troca o cartão das renovações no provedor (PUT subscriptions/{id}/creditCard); sem assinatura → 422.
            if (!IsSimulated && providerSubscription == null)
                throw new BusinessRuleException(FREE_HAS_NO_PAYMENT_MESSAGE);
            // R-10: cartão salvo (ou "salvar este") também vale para as renovações; o token é do cliente da empresa.
            var customerId = !IsSimulated || info.UseSavedCard || info.SaveCard ? await EnsureCustomerAsync(companyId) : null;
            var prepared = await PrepareCardAsync(companyId, info, customerId);
            var result = await GatewayErrors.CallAsync(() =>
                _paymentGateway.UpdateSubscriptionCardAsync(providerSubscription ?? current.ProviderSubscriptionId ?? string.Empty,
                    prepared.Card));
            if (result.Outcome == GatewayCardOutcome.Refused)
                throw new PaymentRefusedException(savedCard: prepared.UsesSavedCard);
            if (result.Outcome == GatewayCardOutcome.Invalid)
                throw new CardInvalidException();
            (cardBrand, cardLast4) = (result.CardBrand ?? prepared.Brand, result.CardLast4 ?? prepared.Last4);
            await _savedCards.SaveAsync(companyId, userId, prepared, null); // 204: o resultado aparece no overview
        }
        else if (providerSubscription != null)
        {
            // Provedor antes da gravação (falha → 503, nada muda); a assinatura e as cobranças pendentes dela mudam de meio.
            await GatewayErrors.CallAsync(() => _paymentGateway.UpdateSubscriptionAsync(providerSubscription,
                new GatewaySubscriptionUpdate { Method = PaymentMapper.CodeOf(method), UpdatePendingPayments = true }));
        }

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var now = _clock.UtcNow;
            var subscription = await LockCurrentAsync(companyId);
            subscription.PaymentMethod = method;
            subscription.CardBrand = cardBrand;
            subscription.CardLast4 = cardLast4;
            subscription.UpdatedAt = now;
            await _subscriptionRepository.UpdateAsync(subscription);
            // PIX/boleto: as cobranças pendentes mudaram de meio no provedor. Cartão: só as próximas renovações (as
            // abertas se pagam pela rota de pagamento, com o cartão).
            var openRenewals = method == PaymentMethod.CreditCard ? new List<Payment>() : await _billingRepository.ListOpenRenewalsAsync(companyId);
            foreach (var renewal in openRenewals)
            {
                renewal.Method = method;
                renewal.UpdatedAt = now;
                await _billingRepository.UpdatePaymentAsync(renewal);
            }

            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }

        _logger.LogInformation("Meio das renovações da empresa {CompanyId} alterado para {Method} pelo usuário {UserId}.",
            companyId, method, userId);
    }
}
