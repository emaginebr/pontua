using Microsoft.Extensions.Logging;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.DTO.Payments;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>
/// Avisos do provedor e reconciliação (005, R-05, data-model.md › Transições). Toda transição roda numa transação com a
/// assinatura travada (<see cref="ISubscriptionService.LockCurrentAsync"/>) e com a cobrança relida depois da trava:
/// webhook repetido, webhook e reconciliação simultâneos produzem um único efeito. Chamadas ao provedor (conferência,
/// cancelamento, estorno) ficam fora da transação.
/// <para>
/// Tentativas de troca (<c>contract</c>/<c>change</c>, US1); renovações geradas pela assinatura recorrente — registradas
/// no <c>PAYMENT_CREATED</c> ou na sincronização das cobranças da assinatura (US2, T029) —; bloqueio por renovação
/// vencida, estornada ou contestada e por estorno da cobrança que ativou o plano (US3, T037).
/// </para>
/// </summary>
public class PaymentEventService : IPaymentEventService
{
    public static readonly TimeSpan SYNC_INTERVAL = TimeSpan.FromSeconds(30);
    public const int ERROR_MAX_LENGTH = 500;

    public const string OVERDUE_REASON = "O prazo de pagamento venceu.";
    public const string CANCELED_REASON = "A cobrança foi cancelada no serviço de pagamento.";
    public const string DECLINED_REASON = "Pagamento não aprovado.";
    public const string REFUNDED_AFTER_CANCEL_REASON = "Pago depois do cancelamento: o valor foi estornado.";
    public const string RENEWAL_DECLINED_REASON = "Cartão recusado; o serviço de pagamento tenta de novo.";

    /// <summary>Antecedência com que a leitura do responsável procura a renovação gerada pelo provedor (sem webhook).</summary>
    public static readonly TimeSpan RENEWAL_LOOKAHEAD = TimeSpan.FromDays(15);

    public const string UNVERIFIED_ERROR =
        "Não foi possível conferir a cobrança no serviço de pagamento; a reconciliação aplica depois.";

    private readonly ISubscriptionService _subscriptionService;
    private readonly ISubscriptionRepository<CompanySubscription, PlanChange> _subscriptionRepository;
    private readonly IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent> _billingRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPaymentGatewayAppService _paymentGateway;
    private readonly IClock _clock;
    private readonly ILogger<PaymentEventService> _logger;

    public PaymentEventService(
        ISubscriptionService subscriptionService,
        ISubscriptionRepository<CompanySubscription, PlanChange> subscriptionRepository,
        IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent> billingRepository,
        IUnitOfWork unitOfWork,
        IPaymentGatewayAppService paymentGateway,
        IClock clock,
        ILogger<PaymentEventService> logger)
    {
        _subscriptionService = subscriptionService;
        _subscriptionRepository = subscriptionRepository;
        _billingRepository = billingRepository;
        _unitOfWork = unitOfWork;
        _paymentGateway = paymentGateway;
        _clock = clock;
        _logger = logger;
    }

    // ---------- Webhook ----------

    public async Task<PaymentEventOutcome> HandleWebhookAsync(PaymentWebhookInfo info)
    {
        if (string.IsNullOrWhiteSpace(info.ProviderEventId))
        {
            _logger.LogWarning("Aviso de pagamento sem id de evento ({Event}): ignorado.", info.Event);
            return PaymentEventOutcome.Ignored;
        }

        // 1. Fora da transação: não confiar só no corpo (skill dotnet-asaas) — a situação vem do provedor.
        var (remote, synced, error) = await VerifyAsync(info);

        // 2. Evento (id único) e transição na mesma transação, com a assinatura travada.
        var actions = new AfterCommit();
        PaymentEventOutcome outcome;
        var now = _clock.UtcNow;
        var webhookEvent = NewEvent(info, now);
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            if (!await _billingRepository.TryInsertEventAsync(webhookEvent))
            {
                await _unitOfWork.RollbackAsync();
                _logger.LogInformation("Aviso {EventId} ({Event}) já recebido: sem efeito.", info.ProviderEventId, info.Event);
                return PaymentEventOutcome.Duplicate;
            }

            outcome = remote == null || info.ProviderPaymentId == null
                ? PaymentEventOutcome.Ignored
                : await ApplyLockedAsync(info.ProviderPaymentId, remote, info.ProviderSubscriptionId, now, synced, actions);
            webhookEvent.ProcessedAt = now;
            webhookEvent.Error = Truncate(error);
            await _billingRepository.UpdateEventAsync(webhookEvent);
            await _unitOfWork.CommitAsync();
        }
        catch (Exception ex) when (ex is DomainException or UniqueConstraintViolationException)
        {
            await _unitOfWork.RollbackAsync();
            _logger.LogWarning("Aviso {EventId} ({Event}) da cobrança {PaymentId} não aplicado: {Error}",
                info.ProviderEventId, info.Event, info.ProviderPaymentId, ex.Message);
            return await RecordFailedEventAsync(info, ex.Message);
        }
        catch
        {
            // Erro de infraestrutura: nada gravado; o webhook responde 500 e o Asaas reenvia.
            await _unitOfWork.RollbackAsync();
            throw;
        }

        await actions.RunAsync(_paymentGateway, _logger);
        _logger.LogInformation("Aviso {EventId} ({Event}) da cobrança {PaymentId}: {Outcome}.",
            info.ProviderEventId, info.Event, info.ProviderPaymentId, outcome);
        return error != null ? PaymentEventOutcome.Failed : outcome;
    }

    /// <summary>
    /// Cobrança confiável do aviso: a do provedor (inexistente → cancelada). Provedor fora: eventos que liberam acesso
    /// não são aplicados (erro registrado; a reconciliação aplica depois); os demais usam os dados do corpo.
    /// </summary>
    private async Task<(GatewayPaymentInfo? Remote, bool Synced, string? Error)> VerifyAsync(PaymentWebhookInfo info)
    {
        if (info.Status == null || string.IsNullOrWhiteSpace(info.ProviderPaymentId))
            return (null, false, null);
        try
        {
            var remote = await _paymentGateway.GetPaymentAsync(info.ProviderPaymentId)
                         ?? new GatewayPaymentInfo { ProviderPaymentId = info.ProviderPaymentId, Status = GatewayCodes.STATUS_CANCELED };
            remote.ProviderSubscriptionId ??= info.ProviderSubscriptionId;
            return (remote, true, null);
        }
        catch (PaymentGatewayFailureException ex)
        {
            _logger.LogWarning("Conferência da cobrança {PaymentId} no provedor falhou ({Kind}).", info.ProviderPaymentId, ex.Kind);
            if (info.ReleasesAccess)
                return (null, false, UNVERIFIED_ERROR);
            return (new GatewayPaymentInfo
            {
                ProviderPaymentId = info.ProviderPaymentId,
                ProviderSubscriptionId = info.ProviderSubscriptionId,
                Status = info.Status,
                Method = info.Method,
                AmountCents = info.AmountCents,
                DueDate = info.DueDate,
                InvoiceUrl = info.InvoiceUrl,
                BankSlipUrl = info.BankSlipUrl
            }, false, null);
        }
    }

    /// <summary>Registra o evento com o erro numa transação nova (a da transição foi desfeita).</summary>
    private async Task<PaymentEventOutcome> RecordFailedEventAsync(PaymentWebhookInfo info, string error)
    {
        var now = _clock.UtcNow;
        var webhookEvent = NewEvent(info, now);
        webhookEvent.ProcessedAt = now;
        webhookEvent.Error = Truncate(error);
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            if (!await _billingRepository.TryInsertEventAsync(webhookEvent))
            {
                await _unitOfWork.RollbackAsync();
                return PaymentEventOutcome.Duplicate;
            }

            await _unitOfWork.CommitAsync();
            return PaymentEventOutcome.Failed;
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }
    }

    private static PaymentWebhookEvent NewEvent(PaymentWebhookInfo info, DateTime now) => new()
    {
        ProviderEventId = info.ProviderEventId.Trim(),
        Event = string.IsNullOrWhiteSpace(info.Event) ? "UNKNOWN" : info.Event.Trim(),
        ProviderPaymentId = info.ProviderPaymentId,
        ReceivedAt = now
    };

    // ---------- Reconciliação ----------

    public Task<PaymentEventOutcome> ApplyAsync(string providerPaymentId, string gatewayStatus, bool synced = false) =>
        ApplyRemoteAsync(new GatewayPaymentInfo { ProviderPaymentId = providerPaymentId, Status = gatewayStatus }, synced);

    /// <summary>Aplica a cobrança vista no provedor numa transação própria e roda as chamadas ao provedor depois do commit.</summary>
    private async Task<PaymentEventOutcome> ApplyRemoteAsync(GatewayPaymentInfo remote, bool synced)
    {
        var actions = new AfterCommit();
        PaymentEventOutcome outcome;
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            outcome = await ApplyLockedAsync(remote.ProviderPaymentId, remote, remote.ProviderSubscriptionId, _clock.UtcNow, synced, actions);
            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }

        await actions.RunAsync(_paymentGateway, _logger);
        return outcome;
    }

    public async Task<PaymentEventOutcome> ReconcileAsync(Payment payment)
    {
        if (!payment.NeedsSync(_clock.UtcNow, SYNC_INTERVAL))
            return PaymentEventOutcome.NoEffect;

        GatewayPaymentInfo? remote;
        try
        {
            remote = await _paymentGateway.GetPaymentAsync(payment.ProviderPaymentId!);
        }
        catch (PaymentGatewayFailureException ex)
        {
            _logger.LogWarning("Reconciliação da cobrança {PaymentId} adiada: provedor indisponível ({Kind}).", payment.PaymentId, ex.Kind);
            return PaymentEventOutcome.NoEffect;
        }

        remote ??= new GatewayPaymentInfo { ProviderPaymentId = payment.ProviderPaymentId!, Status = GatewayCodes.STATUS_CANCELED };
        remote.ProviderSubscriptionId ??= payment.ProviderSubscriptionId;
        return await ApplyRemoteAsync(remote, synced: true);
    }

    public async Task<bool> ReconcileOpenPaymentsAsync(long companyId)
    {
        var applied = await SyncRenewalsAsync(companyId);
        var now = _clock.UtcNow;
        foreach (var payment in await _billingRepository.ListOpenPaymentsAsync(companyId))
        {
            if (!payment.NeedsSync(now, SYNC_INTERVAL))
                continue;
            try
            {
                applied |= await ReconcileAsync(payment) == PaymentEventOutcome.Applied;
            }
            catch (DomainException ex)
            {
                _logger.LogWarning("Reconciliação da cobrança {PaymentId} não aplicada: {Error}", payment.PaymentId, ex.Message);
            }
        }

        return applied;
    }

    /// <summary>
    /// Renovação sem webhook (R-05, ambiente local): perto do fim da vigência e sem renovação conhecida, consulta as
    /// cobranças da assinatura no provedor e registra as novas como no <c>PAYMENT_CREATED</c>. Provedor fora → nada.
    /// </summary>
    private async Task<bool> SyncRenewalsAsync(long companyId)
    {
        if (_paymentGateway.Mode == GatewayCodes.MODE_SIMULATED)
            return false;
        var subscription = await _subscriptionRepository.GetAsync(companyId);
        var providerSubscription = subscription?.ProviderSubscriptionId;
        if (subscription == null || subscription.Plan == PlanCode.Free || subscription.CurrentPeriodEnd == null
            || string.IsNullOrEmpty(providerSubscription) || providerSubscription.StartsWith("sim-", StringComparison.Ordinal)
            || subscription.CurrentPeriodEnd.Value - RENEWAL_LOOKAHEAD > _clock.UtcNow)
            return false;
        if (await _billingRepository.GetOpenRenewalAsync(companyId) != null
            || await _billingRepository.GetConfirmedRenewalStartingAtAsync(companyId, subscription.CurrentPeriodEnd.Value) != null)
            return false;

        List<GatewayPaymentInfo> remotePayments;
        try
        {
            remotePayments = await _paymentGateway.ListSubscriptionPaymentsAsync(providerSubscription);
        }
        catch (PaymentGatewayFailureException ex)
        {
            _logger.LogWarning("Busca das renovações da empresa {CompanyId} adiada: provedor indisponível ({Kind}).", companyId, ex.Kind);
            return false;
        }

        var applied = false;
        foreach (var remote in remotePayments.Where(p => p.Status is GatewayCodes.STATUS_PENDING or GatewayCodes.STATUS_OVERDUE
                     or GatewayCodes.STATUS_CONFIRMED))
        {
            if (await _billingRepository.GetPaymentByProviderIdAsync(remote.ProviderPaymentId) != null)
                continue;
            remote.ProviderSubscriptionId ??= providerSubscription;
            applied |= await ApplyRemoteAsync(remote, synced: true) == PaymentEventOutcome.Applied;
        }

        return applied;
    }

    // ---------- Transições ----------

    /// <summary>
    /// Trava a assinatura da empresa da cobrança, relê a cobrança e aplica a transição (exige transação aberta).
    /// Cobrança desconhecida da assinatura vigente → renovação nova (US2). <paramref name="synced"/> marca a consulta ao
    /// provedor (<c>last_synced_at</c>).
    /// </summary>
    private async Task<PaymentEventOutcome> ApplyLockedAsync(
        string providerPaymentId, GatewayPaymentInfo remote, string? providerSubscriptionId, DateTime now, bool synced,
        AfterCommit actions)
    {
        var newStatus = PaymentMapper.ParseStatus(remote.Status);
        var found = await _billingRepository.GetPaymentByProviderIdAsync(providerPaymentId);
        if (found == null)
            return await RegisterRenewalAsync(providerPaymentId, remote, providerSubscriptionId ?? remote.ProviderSubscriptionId,
                newStatus, now, actions);

        var subscription = await _subscriptionService.LockCurrentAsync(found.CompanyId);
        // Relida depois da trava: outra transação (webhook ou reconciliação) pode tê-la mudado.
        var payment = await _billingRepository.GetPaymentAsync(found.PaymentId) ?? found;

        var outcome = payment.IsChangeAttempt
            ? await ApplyChangeAttemptAsync(subscription, payment, newStatus, now, actions)
            : await ApplyRenewalAsync(subscription, payment, newStatus, now, actions);

        if (synced || outcome == PaymentEventOutcome.Applied)
        {
            if (synced)
                payment.LastSyncedAt = now;
            payment.UpdatedAt = now;
            await _billingRepository.UpdatePaymentAsync(payment);
        }

        return outcome;
    }

    /// <summary>
    /// Tentativa de troca (US1, data-model.md › Transições): confirmação aplica o plano (e cancela a assinatura
    /// anterior); vencida/cancelada/recusada encerra a tentativa e cancela a assinatura nova; pago depois de
    /// cancelado/recusado → estorno (FR-016); status final não muda.
    /// </summary>
    private async Task<PaymentEventOutcome> ApplyChangeAttemptAsync(
        CompanySubscription subscription, Payment payment, PaymentStatus newStatus, DateTime now, AfterCommit actions)
    {
        switch (payment.Status)
        {
            case PaymentStatus.Pending or PaymentStatus.Overdue:
                if (newStatus == PaymentStatus.Confirmed)
                {
                    // Cancela a assinatura anterior, alinha o vencimento e desbloqueia (depois do commit, via UoW).
                    await _subscriptionService.ActivateChangeAsync(subscription, payment, now);
                    return PaymentEventOutcome.Applied;
                }

                if (newStatus is PaymentStatus.Overdue or PaymentStatus.Canceled or PaymentStatus.Declined or PaymentStatus.Refunded)
                {
                    payment.Status = newStatus == PaymentStatus.Declined ? PaymentStatus.Declined : PaymentStatus.Canceled;
                    payment.CanceledAt = now;
                    payment.FailureReason = newStatus switch
                    {
                        PaymentStatus.Overdue => OVERDUE_REASON,
                        PaymentStatus.Declined => DECLINED_REASON,
                        _ => CANCELED_REASON
                    };
                    actions.CancelSubscription(payment.ProviderSubscriptionId);
                    _logger.LogInformation("Tentativa de troca {PaymentId} da empresa {CompanyId} encerrada ({Status}); o plano não muda.",
                        payment.PaymentId, payment.CompanyId, payment.Status);
                    return PaymentEventOutcome.Applied;
                }

                return PaymentEventOutcome.NoEffect;

            case PaymentStatus.Canceled or PaymentStatus.Declined:
                if (newStatus != PaymentStatus.Confirmed)
                    return PaymentEventOutcome.NoEffect;
                // FR-016: pago depois que a empresa mudou de ideia → estorno, plano não muda.
                payment.Status = PaymentStatus.Refunded;
                payment.RefundedAt = now;
                payment.FailureReason = REFUNDED_AFTER_CANCEL_REASON;
                actions.Refund(payment.ProviderPaymentId);
                _logger.LogInformation("Cobrança {PaymentId} da empresa {CompanyId} paga depois do cancelamento: estorno solicitado.",
                    payment.PaymentId, payment.CompanyId);
                return PaymentEventOutcome.Applied;

            case PaymentStatus.Confirmed:
                if (newStatus != PaymentStatus.Refunded)
                    return PaymentEventOutcome.NoEffect;
                // Estorno/contestação da cobrança que ativou o plano vigente = falta de pagamento do período (US3).
                payment.Status = PaymentStatus.Refunded;
                payment.RefundedAt = now;
                _logger.LogWarning("Cobrança {PaymentId} da empresa {CompanyId} estornada/contestada depois de confirmada.",
                    payment.PaymentId, payment.CompanyId);
                if (payment.ProviderSubscriptionId != null && payment.ProviderSubscriptionId == subscription.ProviderSubscriptionId)
                    await _subscriptionService.BlockAsync(subscription, payment.PaymentId, now);
                return PaymentEventOutcome.Applied;

            default:
                return PaymentEventOutcome.NoEffect;
        }
    }

    /// <summary>
    /// Renovação (US2/US3, data-model.md › Transições): confirmada → aplica a vigência do fim anterior (paga antes do fim
    /// → aplicada na virada) e desbloqueia; vencida → bloqueia; cancelada → encerrada (o bloqueio preguiçoso cobre);
    /// cartão recusado → segue pendente (o provedor tenta de novo); confirmada e depois estornada/contestada → bloqueia;
    /// cancelada e paga mesmo assim → estorno (FR-016).
    /// </summary>
    private async Task<PaymentEventOutcome> ApplyRenewalAsync(
        CompanySubscription subscription, Payment payment, PaymentStatus newStatus, DateTime now, AfterCommit actions)
    {
        switch (payment.Status)
        {
            case PaymentStatus.Pending or PaymentStatus.Overdue:
                switch (newStatus)
                {
                    case PaymentStatus.Confirmed:
                        if (payment.PeriodStart == null || payment.PeriodStart <= now)
                            await _subscriptionService.ApplyRenewalAsync(subscription, payment, now);
                        else
                            await _subscriptionService.ConfirmPrepaidAsync(payment, now);
                        return PaymentEventOutcome.Applied;

                    case PaymentStatus.Overdue when payment.Status == PaymentStatus.Pending:
                        payment.Status = PaymentStatus.Overdue;
                        payment.FailureReason = OVERDUE_REASON;
                        if (payment.ProviderSubscriptionId == subscription.ProviderSubscriptionId)
                            await _subscriptionService.BlockAsync(subscription, payment.PaymentId, now);
                        return PaymentEventOutcome.Applied;

                    case PaymentStatus.Canceled or PaymentStatus.Refunded:
                        payment.Status = PaymentStatus.Canceled;
                        payment.CanceledAt = now;
                        payment.FailureReason = CANCELED_REASON;
                        return PaymentEventOutcome.Applied;

                    case PaymentStatus.Declined when payment.FailureReason != RENEWAL_DECLINED_REASON:
                        payment.FailureReason = RENEWAL_DECLINED_REASON;
                        return PaymentEventOutcome.Applied;

                    default:
                        return PaymentEventOutcome.NoEffect;
                }

            case PaymentStatus.Canceled or PaymentStatus.Declined:
                if (newStatus != PaymentStatus.Confirmed)
                    return PaymentEventOutcome.NoEffect;
                payment.Status = PaymentStatus.Refunded;
                payment.RefundedAt = now;
                payment.FailureReason = REFUNDED_AFTER_CANCEL_REASON;
                actions.Refund(payment.ProviderPaymentId);
                return PaymentEventOutcome.Applied;

            case PaymentStatus.Confirmed:
                if (newStatus != PaymentStatus.Refunded)
                    return PaymentEventOutcome.NoEffect;
                payment.Status = PaymentStatus.Refunded;
                payment.RefundedAt = now;
                _logger.LogWarning("Renovação {PaymentId} da empresa {CompanyId} estornada/contestada.", payment.PaymentId, payment.CompanyId);
                if (payment.ProviderSubscriptionId == subscription.ProviderSubscriptionId)
                    await _subscriptionService.BlockAsync(subscription, payment.PaymentId, now);
                return PaymentEventOutcome.Applied;

            default:
                return PaymentEventOutcome.NoEffect;
        }
    }

    /// <summary>
    /// Cobrança desconhecida (US2, <c>PAYMENT_CREATED</c> ou sincronização): se pertence à assinatura vigente da empresa
    /// no provedor, é a renovação da próxima vigência — grava <c>renewal</c> (plano agendado pago, se houver) e aplica a
    /// situação. Com o Grátis agendado, é cancelada na hora (FR-009). Outras → ignoradas.
    /// </summary>
    private async Task<PaymentEventOutcome> RegisterRenewalAsync(
        string providerPaymentId, GatewayPaymentInfo remote, string? providerSubscriptionId, PaymentStatus newStatus,
        DateTime now, AfterCommit actions)
    {
        if (string.IsNullOrEmpty(providerSubscriptionId))
        {
            _logger.LogInformation("Cobrança {PaymentId} desconhecida no Pontua: aviso ignorado.", providerPaymentId);
            return PaymentEventOutcome.Ignored;
        }

        var owner = await _subscriptionRepository.GetByProviderSubscriptionIdAsync(providerSubscriptionId);
        if (owner == null)
        {
            _logger.LogInformation("Cobrança {PaymentId} de assinatura desconhecida: aviso ignorado.", providerPaymentId);
            return PaymentEventOutcome.Ignored;
        }

        var subscription = await _subscriptionService.LockCurrentAsync(owner.CompanyId);
        if (subscription.ProviderSubscriptionId != providerSubscriptionId || subscription.Plan == PlanCode.Free
            || subscription.CurrentPeriodEnd == null)
            return PaymentEventOutcome.Ignored;
        if (await _billingRepository.GetPaymentByProviderIdAsync(providerPaymentId) != null)
            return PaymentEventOutcome.NoEffect; // registrada por outra transação enquanto esperava a trava

        var start = subscription.CurrentPeriodEnd.Value;
        var prepaid = await _billingRepository.GetConfirmedRenewalStartingAtAsync(subscription.CompanyId, start);
        if (prepaid?.PeriodEnd != null)
            start = prepaid.PeriodEnd.Value;
        var (plan, period) = SubscriptionService.RenewalTarget(subscription);
        var payment = await _billingRepository.InsertPaymentAsync(new Payment
        {
            CompanyId = subscription.CompanyId,
            Kind = PaymentKind.Renewal,
            Plan = plan,
            BillingPeriod = period,
            AmountCents = remote.AmountCents > 0 ? remote.AmountCents : PlanCatalog.PriceCents(plan, period),
            Method = PaymentMapper.ParseMethod(remote.Method) ?? subscription.PaymentMethod ?? PaymentMethod.Pix,
            Status = PaymentStatus.Pending,
            DueDate = remote.DueDate ?? DateOnly.FromDateTime(start),
            ProviderPaymentId = providerPaymentId,
            ProviderSubscriptionId = providerSubscriptionId,
            InvoiceUrl = remote.InvoiceUrl,
            BankSlipUrl = remote.BankSlipUrl,
            PeriodStart = start,
            PeriodEnd = start.AddMonths((int)period),
            LastSyncedAt = now,
            CreatedAt = now,
            UpdatedAt = now
        });
        _logger.LogInformation("Renovação {PaymentId} registrada para a empresa {CompanyId} ({Plan}/{Period}).",
            payment.PaymentId, subscription.CompanyId, plan, period);

        if (subscription.ScheduledPlan == PlanCode.Free && newStatus != PaymentStatus.Confirmed)
        {
            payment.Status = PaymentStatus.Canceled;
            payment.CanceledAt = now;
            payment.FailureReason = SubscriptionService.SCHEDULED_FREE_RENEWAL_REASON;
            actions.CancelPayment(providerPaymentId);
        }
        else
        {
            await ApplyRenewalAsync(subscription, payment, newStatus, now, actions);
        }

        payment.UpdatedAt = now;
        await _billingRepository.UpdatePaymentAsync(payment);
        return PaymentEventOutcome.Applied;
    }

    private static string? Truncate(string? value) =>
        value == null || value.Length <= ERROR_MAX_LENGTH ? value : value[..ERROR_MAX_LENGTH];

    /// <summary>Chamadas ao provedor feitas só depois do commit (nunca com a trava retida), em melhor esforço.</summary>
    private sealed class AfterCommit
    {
        private readonly List<string> _subscriptionsToCancel = new();
        private readonly List<string> _paymentsToRefund = new();
        private readonly List<string> _paymentsToCancel = new();

        public void CancelPayment(string? providerPaymentId)
        {
            if (!string.IsNullOrEmpty(providerPaymentId))
                _paymentsToCancel.Add(providerPaymentId);
        }

        public void CancelSubscription(string? providerSubscriptionId)
        {
            if (!string.IsNullOrEmpty(providerSubscriptionId))
                _subscriptionsToCancel.Add(providerSubscriptionId);
        }

        public void Refund(string? providerPaymentId)
        {
            if (!string.IsNullOrEmpty(providerPaymentId))
                _paymentsToRefund.Add(providerPaymentId);
        }

        public async Task RunAsync(IPaymentGatewayAppService gateway, ILogger logger)
        {
            foreach (var id in _subscriptionsToCancel.Distinct())
            {
                try
                {
                    await gateway.CancelSubscriptionAsync(id);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Falha ao cancelar a assinatura {SubscriptionId} no provedor de pagamento.", id);
                }
            }

            foreach (var id in _paymentsToCancel.Distinct())
            {
                try
                {
                    await gateway.CancelPaymentAsync(id);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Falha ao cancelar a cobrança {PaymentId} no provedor de pagamento.", id);
                }
            }

            foreach (var id in _paymentsToRefund.Distinct())
            {
                try
                {
                    await gateway.RefundPaymentAsync(id);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Falha ao estornar a cobrança {PaymentId} no provedor de pagamento: estornar manualmente.", id);
                }
            }
        }
    }
}
