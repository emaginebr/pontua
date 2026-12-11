using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.DTO.Payments;
using Pontua.DTO.Settings;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>
/// Ponto único de aplicação de pagamento (005 R-05; 008 R-04): webhook, cartão aprovado na hora, leitura da cobrança e
/// conciliação. A cobrança é sempre relida no provedor (nunca se confia só no corpo do aviso); confirmada com o valor
/// cobrado → aplica, com valor diferente → <see cref="PaymentStatus.Review"/> sem liberar nada. Toda transição roda numa
/// transação com a assinatura travada (<see cref="ISubscriptionService.LockCurrentAsync"/>) e com a cobrança relida
/// depois da trava; a aplicação do plano passa por <c>applied_at</c> atômico
/// (<c>IBillingRepository.TryMarkAppliedAsync</c>, dentro de <see cref="ISubscriptionService.ActivateChangeAsync"/> e
/// <see cref="ISubscriptionService.ApplyRenewalAsync"/>): webhook repetido, webhook, polling e conciliação simultâneos
/// produzem um único efeito. Chamadas ao provedor (conferência, cancelamento, estorno, ajuste da assinatura) ficam fora
/// da transação; as feitas depois do commit não desfazem a aplicação (a rotina diária corrige).
/// <para>
/// Tentativas de troca (<c>contract</c>/<c>change</c>); renovações geradas pela assinatura recorrente — registradas no
/// <c>PAYMENT_CREATED</c> ou na sincronização das cobranças da assinatura —; bloqueio por renovação vencida, estornada
/// ou contestada e por estorno da cobrança que ativou o plano. Nada de dados de cartão ou pessoais em log.
/// </para>
/// </summary>
public class PaymentEventService : IPaymentEventService
{
    public const int ERROR_MAX_LENGTH = 500;
    public const string PAYMENT_EVENT_PREFIX = "PAYMENT_";

    public const string OVERDUE_REASON = "O prazo de pagamento venceu.";
    public const string CANCELED_REASON = "A cobrança foi cancelada no serviço de pagamento.";
    public const string DECLINED_REASON = "Pagamento não aprovado.";
    public const string REFUNDED_AFTER_CANCEL_REASON = "Pago depois do cancelamento: o valor foi estornado.";
    public const string RENEWAL_DECLINED_REASON = "Cartão recusado; o serviço de pagamento tenta de novo.";

    /// <summary>008 (R-04): valor confirmado diferente do cobrado — tratada manualmente, nada liberado.</summary>
    public const string REVIEW_REASON = "Valor pago diferente do cobrado: em conferência.";

    /// <summary>Erro interno registrado no evento (sem a mensagem da exceção, que pode trazer dados externos).</summary>
    public const string UNEXPECTED_ERROR = "Erro inesperado ao processar o aviso; a conciliação aplica depois.";

    /// <summary>Antecedência com que a leitura do responsável procura a renovação gerada pelo provedor (sem webhook).</summary>
    public static readonly TimeSpan RENEWAL_LOOKAHEAD = TimeSpan.FromDays(15);

    public const string UNVERIFIED_ERROR =
        "Não foi possível conferir a cobrança no serviço de pagamento; a reconciliação aplica depois.";

    private readonly ISubscriptionService _subscriptionService;
    private readonly ISubscriptionRepository<CompanySubscription, PlanChange> _subscriptionRepository;
    private readonly IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent, CompanySavedCard, PaymentReconciliationRun> _billingRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPaymentGatewayAppService _paymentGateway;
    private readonly IClock _clock;
    private readonly PaymentsSettings _settings;
    private readonly ISavedCardService _savedCards;
    private readonly IPaymentEmails _emails;
    private readonly ILogger<PaymentEventService> _logger;

    public PaymentEventService(
        ISubscriptionService subscriptionService,
        ISubscriptionRepository<CompanySubscription, PlanChange> subscriptionRepository,
        IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent, CompanySavedCard, PaymentReconciliationRun> billingRepository,
        IUnitOfWork unitOfWork,
        IPaymentGatewayAppService paymentGateway,
        IClock clock,
        IOptions<PaymentsSettings> settings,
        ISavedCardService savedCards,
        IPaymentEmails emails,
        ILogger<PaymentEventService> logger)
    {
        _subscriptionService = subscriptionService;
        _subscriptionRepository = subscriptionRepository;
        _billingRepository = billingRepository;
        _unitOfWork = unitOfWork;
        _paymentGateway = paymentGateway;
        _clock = clock;
        _settings = settings.Value;
        _savedCards = savedCards;
        _emails = emails;
        _logger = logger;
    }

    public TimeSpan SyncInterval => TimeSpan.FromSeconds(_settings.PollingMinIntervalSeconds);

    // ---------- Webhook ----------

    public async Task<PaymentEventOutcome> HandleWebhookAsync(PaymentWebhookInfo info)
    {
        if (string.IsNullOrWhiteSpace(info.ProviderEventId))
        {
            _logger.LogWarning("Aviso de pagamento sem id de evento ({Event}): ignorado.", info.Event);
            return PaymentEventOutcome.Ignored;
        }

        // 1. Fora da transação: só PAYMENT_* com cobrança e situação; a situação vem do provedor (conferência).
        var relevant = IsPaymentEvent(info);
        var (remote, synced, error) = relevant ? await VerifyAsync(info) : (null, false, null);

        // 2. Evento (id único), transição e outcome na mesma transação, com a assinatura travada.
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

            outcome = remote == null
                ? error != null ? PaymentEventOutcome.Failed : PaymentEventOutcome.Ignored
                : await ApplyLockedAsync(remote, now, synced, actions);
            webhookEvent.ProcessedAt = now;
            webhookEvent.Error = Truncate(error);
            webhookEvent.Outcome = ToWebhookOutcome(outcome);
            await _billingRepository.UpdateEventAsync(webhookEvent);
            await _unitOfWork.CommitAsync();
        }
        catch (Exception ex) when (ex is DomainException or UniqueConstraintViolationException)
        {
            await _unitOfWork.RollbackAsync();
            _logger.LogWarning("Aviso {EventId} ({Event}) da cobrança {PaymentId} não aplicado: {Error}",
                info.ProviderEventId, info.Event, info.ProviderPaymentId, ex.Message);
            return await RecordFailedEventAsync(info, ex is DomainException ? ex.Message : UNEXPECTED_ERROR);
        }
        catch (Exception ex)
        {
            // Erro de infraestrutura: o webhook responde 200 mesmo assim (respostas não-2xx pausam a fila do provedor);
            // a conciliação relê a cobrança depois. Só o tipo no log (a mensagem pode trazer dados externos).
            await _unitOfWork.RollbackAsync();
            _logger.LogError("Aviso {EventId} ({Event}) da cobrança {PaymentId} falhou ({ExceptionType}); a conciliação aplica depois.",
                info.ProviderEventId, info.Event, info.ProviderPaymentId, ex.GetType().Name);
            return await TryRecordFailedEventAsync(info);
        }

        await actions.RunAsync(_paymentGateway, _logger);
        _logger.LogInformation("Aviso {EventId} ({Event}) da cobrança {PaymentId}: {Outcome}.",
            info.ProviderEventId, info.Event, info.ProviderPaymentId, outcome);
        return outcome;
    }

    /// <summary>Contrato do aviso (passo 4): só <c>PAYMENT_*</c> com id de cobrança e situação reconhecida.</summary>
    private static bool IsPaymentEvent(PaymentWebhookInfo info) =>
        info.Event.StartsWith(PAYMENT_EVENT_PREFIX, StringComparison.Ordinal)
        && !string.IsNullOrWhiteSpace(info.ProviderPaymentId)
        && info.Status != null;

    /// <summary>Resultado interno → <c>payment_webhook_events.outcome</c>.</summary>
    public static PaymentWebhookOutcome ToWebhookOutcome(PaymentEventOutcome outcome) => outcome switch
    {
        PaymentEventOutcome.Applied => PaymentWebhookOutcome.Applied,
        PaymentEventOutcome.Duplicate => PaymentWebhookOutcome.Duplicate,
        PaymentEventOutcome.UnknownPayment => PaymentWebhookOutcome.UnknownPayment,
        PaymentEventOutcome.AmountMismatch => PaymentWebhookOutcome.AmountMismatch,
        PaymentEventOutcome.Failed => PaymentWebhookOutcome.Error,
        _ => PaymentWebhookOutcome.Ignored
    };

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
            // A recusa do cartão (captura recusada / reprovada na análise) só chega pelo evento: a cobrança no provedor
            // continua "pendente". Confirmada no provedor prevalece.
            if (info.Status == GatewayCodes.STATUS_DECLINED
                && remote.Status is GatewayCodes.STATUS_PENDING or GatewayCodes.STATUS_OVERDUE)
                remote.Status = GatewayCodes.STATUS_DECLINED;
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
                DueDate = info.DueDate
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
        webhookEvent.Outcome = PaymentWebhookOutcome.Error;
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

    /// <summary>Registra o erro em melhor esforço (o banco pode ser a causa da falha).</summary>
    private async Task<PaymentEventOutcome> TryRecordFailedEventAsync(PaymentWebhookInfo info)
    {
        try
        {
            return await RecordFailedEventAsync(info, UNEXPECTED_ERROR);
        }
        catch (Exception ex)
        {
            _logger.LogError("Aviso {EventId} não registrado ({ExceptionType}).", info.ProviderEventId, ex.GetType().Name);
            return PaymentEventOutcome.Failed;
        }
    }

    private static PaymentWebhookEvent NewEvent(PaymentWebhookInfo info, DateTime now) => new()
    {
        ProviderEventId = info.ProviderEventId.Trim(),
        Event = string.IsNullOrWhiteSpace(info.Event) ? "UNKNOWN" : info.Event.Trim(),
        ProviderPaymentId = info.ProviderPaymentId,
        ReceivedAt = now
    };

    // ---------- Ponto único e reconciliação ----------

    public async Task<PaymentEventOutcome> ApplyAsync(string providerPaymentId, string? providerSubscriptionId = null)
    {
        GatewayPaymentInfo? remote;
        try
        {
            remote = await _paymentGateway.GetPaymentAsync(providerPaymentId);
        }
        catch (PaymentGatewayFailureException ex)
        {
            _logger.LogWarning("Conferência da cobrança {PaymentId} adiada: provedor indisponível ({Kind}).", providerPaymentId, ex.Kind);
            return PaymentEventOutcome.NoEffect;
        }

        // Inexistente no provedor (apagada) = cancelada.
        remote ??= new GatewayPaymentInfo { ProviderPaymentId = providerPaymentId, Status = GatewayCodes.STATUS_CANCELED };
        remote.ProviderPaymentId = string.IsNullOrEmpty(remote.ProviderPaymentId) ? providerPaymentId : remote.ProviderPaymentId;
        remote.ProviderSubscriptionId ??= providerSubscriptionId;
        return await ApplyRemoteAsync(remote, synced: true);
    }

    /// <summary>Aplica a cobrança vista no provedor numa transação própria e roda as chamadas ao provedor depois do commit.</summary>
    private async Task<PaymentEventOutcome> ApplyRemoteAsync(GatewayPaymentInfo remote, bool synced)
    {
        var actions = new AfterCommit();
        PaymentEventOutcome outcome;
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            outcome = await ApplyLockedAsync(remote, _clock.UtcNow, synced, actions);
            await _unitOfWork.CommitAsync();
        }
        catch (UniqueConstraintViolationException)
        {
            // Renovação registrada por outra transação ao mesmo tempo: o efeito já existe.
            await _unitOfWork.RollbackAsync();
            return PaymentEventOutcome.NoEffect;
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
        // R-07: desligado → não há provedor para reler (a tela mostra o último estado conhecido).
        if (PaymentsDisabled || !payment.NeedsSync(_clock.UtcNow, SyncInterval))
            return PaymentEventOutcome.NoEffect;
        return await ApplyAsync(payment.ProviderPaymentId!, payment.ProviderSubscriptionId);
    }

    private bool PaymentsDisabled => _paymentGateway.Mode == GatewayCodes.MODE_DISABLED;

    public async Task<bool> ReconcileOpenPaymentsAsync(long companyId)
    {
        if (PaymentsDisabled)
            return false; // R-07: só as partes locais (viradas) seguem
        var applied = await SyncRenewalsAsync(companyId);
        var now = _clock.UtcNow;
        foreach (var payment in await _billingRepository.ListOpenPaymentsAsync(companyId))
        {
            if (!payment.NeedsSync(now, SyncInterval))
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
        if (_paymentGateway.Mode is GatewayCodes.MODE_SIMULATED or GatewayCodes.MODE_DISABLED)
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
            // Situação e valor vieram agora do provedor (lista da assinatura): aplica sem nova consulta.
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
    private async Task<PaymentEventOutcome> ApplyLockedAsync(GatewayPaymentInfo remote, DateTime now, bool synced, AfterCommit actions)
    {
        var newStatus = PaymentMapper.ParseStatus(remote.Status);
        var found = await _billingRepository.GetPaymentByProviderIdAsync(remote.ProviderPaymentId);
        if (found == null)
            return await RegisterRenewalAsync(remote, newStatus, now, actions);

        var subscription = await _subscriptionService.LockCurrentAsync(found.CompanyId);
        // Relida depois da trava: outra transação (webhook, polling ou conciliação) pode tê-la mudado.
        var payment = await _billingRepository.GetPaymentAsync(found.PaymentId) ?? found;

        var outcome = payment.IsChangeAttempt
            ? await ApplyChangeAttemptAsync(subscription, payment, remote, newStatus, now, actions)
            : await ApplyRenewalAsync(subscription, payment, remote, newStatus, now, actions);

        if (synced || outcome is PaymentEventOutcome.Applied or PaymentEventOutcome.AmountMismatch)
        {
            if (synced)
                payment.LastSyncedAt = now;
            payment.UpdatedAt = now;
            await _billingRepository.UpdatePaymentAsync(payment);
        }

        return outcome;
    }

    /// <summary>
    /// Conferência de valor (R-04): confirmada no provedor com valor diferente do cobrado → <see cref="PaymentStatus.Review"/>,
    /// nada liberado (tratada manualmente). Nulo = valor confere.
    /// </summary>
    private PaymentEventOutcome? CheckAmount(Payment payment, GatewayPaymentInfo remote)
    {
        if (remote.AmountCents == payment.AmountCents)
            return null;

        payment.Status = PaymentStatus.Review;
        payment.FailureReason = REVIEW_REASON;
        _logger.LogWarning("Cobrança {PaymentId} da empresa {CompanyId} confirmada com {RemoteCents} centavos, cobrados {AmountCents}: " +
                           "em conferência, nada liberado.", payment.PaymentId, payment.CompanyId, remote.AmountCents, payment.AmountCents);
        return PaymentEventOutcome.AmountMismatch;
    }

    /// <summary>
    /// Tentativa de troca (US1, data-model.md › Transições): confirmação aplica o plano (e cancela a assinatura
    /// anterior); vencida/cancelada/recusada encerra a tentativa e cancela a assinatura nova; pago depois de
    /// cancelado/recusado → estorno (FR-016); status final não muda.
    /// </summary>
    private async Task<PaymentEventOutcome> ApplyChangeAttemptAsync(
        CompanySubscription subscription, Payment payment, GatewayPaymentInfo remote, PaymentStatus newStatus, DateTime now,
        AfterCommit actions)
    {
        switch (payment.Status)
        {
            case PaymentStatus.Pending or PaymentStatus.Overdue:
                if (newStatus == PaymentStatus.Confirmed)
                {
                    if (CheckAmount(payment, remote) is { } mismatch)
                        return mismatch;
                    // applied_at atômico; cancela a assinatura anterior, alinha o vencimento e desbloqueia (depois do commit).
                    return await _subscriptionService.ActivateChangeAsync(subscription, payment, now)
                        ? PaymentEventOutcome.Applied
                        : PaymentEventOutcome.NoEffect;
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
                    await _savedCards.ForgetIfSavedByAsync(payment); // R-10: a cobrança que salvou terminou sem pagamento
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
        CompanySubscription subscription, Payment payment, GatewayPaymentInfo remote, PaymentStatus newStatus, DateTime now,
        AfterCommit actions)
    {
        switch (payment.Status)
        {
            case PaymentStatus.Pending or PaymentStatus.Overdue:
                switch (newStatus)
                {
                    case PaymentStatus.Confirmed:
                        if (CheckAmount(payment, remote) is { } mismatch)
                            return mismatch;
                        if (payment.PeriodStart == null || payment.PeriodStart <= now)
                        {
                            if (!await _subscriptionService.ApplyRenewalAsync(subscription, payment, now))
                                return PaymentEventOutcome.NoEffect;
                            await _emails.RenewalConfirmedAsync(payment); // R-06
                            return PaymentEventOutcome.Applied;
                        }

                        // Paga antes do fim da vigência: confirmada agora, aplicada (applied_at) na virada.
                        await _subscriptionService.ConfirmPrepaidAsync(payment, now);
                        await _emails.RenewalConfirmedAsync(payment); // R-06
                        return PaymentEventOutcome.Applied;

                    case PaymentStatus.Overdue when payment.Status == PaymentStatus.Pending:
                        payment.Status = PaymentStatus.Overdue;
                        payment.FailureReason = OVERDUE_REASON;
                        // R-06: o aviso de vencida diz que o uso fica suspenso — só vai quando o bloqueio de fato acontece
                        // (renovação de assinatura anterior ou empresa já bloqueada → sem aviso).
                        if (payment.ProviderSubscriptionId == subscription.ProviderSubscriptionId
                            && await _subscriptionService.BlockAsync(subscription, payment.PaymentId, now))
                            await _emails.RenewalOverdueAsync(payment);
                        return PaymentEventOutcome.Applied;

                    case PaymentStatus.Canceled or PaymentStatus.Refunded:
                        payment.Status = PaymentStatus.Canceled;
                        payment.CanceledAt = now;
                        payment.FailureReason = CANCELED_REASON;
                        await _savedCards.ForgetIfSavedByAsync(payment); // R-10
                        return PaymentEventOutcome.Applied;

                    case PaymentStatus.Declined when payment.FailureReason != RENEWAL_DECLINED_REASON:
                        payment.FailureReason = RENEWAL_DECLINED_REASON;
                        await _emails.RenewalRefusedAsync(payment); // R-06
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
        GatewayPaymentInfo remote, PaymentStatus newStatus, DateTime now, AfterCommit actions)
    {
        var providerPaymentId = remote.ProviderPaymentId;
        var providerSubscriptionId = remote.ProviderSubscriptionId;
        if (string.IsNullOrEmpty(providerSubscriptionId))
        {
            _logger.LogInformation("Cobrança {PaymentId} desconhecida no Pontua: aviso ignorado.", providerPaymentId);
            return PaymentEventOutcome.UnknownPayment;
        }

        var owner = await _subscriptionRepository.GetByProviderSubscriptionIdAsync(providerSubscriptionId);
        if (owner == null)
        {
            _logger.LogInformation("Cobrança {PaymentId} de assinatura desconhecida: aviso ignorado.", providerPaymentId);
            return PaymentEventOutcome.UnknownPayment;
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
            ListAmountCents = PlanCatalog.PriceCents(plan, period),
            AmountCents = remote.AmountCents > 0 ? remote.AmountCents : PlanCatalog.PriceCents(plan, period),
            Method = PaymentMapper.ParseMethod(remote.Method) ?? subscription.PaymentMethod ?? PaymentMethod.Pix,
            Status = PaymentStatus.Pending,
            DueDate = remote.DueDate ?? DateOnly.FromDateTime(start),
            ProviderPaymentId = providerPaymentId,
            ProviderSubscriptionId = providerSubscriptionId,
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
            await ApplyRenewalAsync(subscription, payment, remote, newStatus, now, actions);
            // R-06: renovação nova em PIX/boleto ainda aberta → aviso com o link da página do plano.
            if (payment.Status == PaymentStatus.Pending && payment.FailureReason == null)
                await _emails.RenewalCreatedAsync(payment);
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
