using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pontua.Domain.Enums;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.DTO.Payments;
using Pontua.DTO.Settings;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>
/// Conciliação em segundo plano (008, R-05; FR-012/FR-013; SC-003: avisos desligados → aplicado em até 15 min). Cada
/// item roda num escopo de DI próprio (contexto e unidade de trabalho novos) e num <c>try/catch</c> próprio: o erro é
/// contado em <see cref="PaymentReconciliationRun.ItemsFailed"/> e a rodada segue. Logs só com contadores e tipo do erro.
/// </summary>
public class PaymentReconciliationRunner : IPaymentReconciliationRunner
{
    /// <summary>Retenção das rodadas frequentes.</summary>
    public static readonly TimeSpan RUN_RETENTION = TimeSpan.FromDays(30);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IClock _clock;
    private readonly PaymentsSettings _settings;
    private readonly ILogger<PaymentReconciliationRunner> _logger;

    public PaymentReconciliationRunner(IServiceScopeFactory scopeFactory, IClock clock, IOptions<PaymentsSettings> settings,
        ILogger<PaymentReconciliationRunner> logger)
    {
        _scopeFactory = scopeFactory;
        _clock = clock;
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task<PaymentReconciliationRun> RunFrequentAsync(CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var run = new PaymentReconciliationRun { Kind = PaymentReconciliationRunKind.Frequent, StartedAt = now };

        if (await IsProviderEnabledAsync())
        {
            var syncedBefore = now.AddMinutes(-_settings.ReconciliationPendingAgeMinutes);
            var open = await QueryAsync(sp => Billing(sp).ListPaymentsToReconcileAsync(syncedBefore, _settings.ReconciliationBatchSize));
            foreach (var payment in open)
                await RunItemAsync(run, cancellationToken, async sp =>
                {
                    var outcome = await sp.GetRequiredService<IPaymentEventService>()
                        .ApplyAsync(payment.ProviderPaymentId!, payment.ProviderSubscriptionId);
                    return outcome is PaymentEventOutcome.Applied or PaymentEventOutcome.AmountMismatch;
                });

            var unlinked = await QueryAsync(sp => Billing(sp).ListUnlinkedChangeAttemptsAsync(syncedBefore, _settings.ReconciliationBatchSize));
            foreach (var attempt in unlinked)
                await RunItemAsync(run, cancellationToken,
                    sp => sp.GetRequiredService<ISubscriptionService>().ResolveUnlinkedAttemptAsync(attempt.PaymentId));

            // R-07 (T040): cancelamentos que ficaram pendentes enquanto o pagamento estava desligado.
            var cancelPending = await QueryAsync(sp => Subscriptions(sp).ListCompanyIdsWithProviderCancelPendingAsync(_settings.ReconciliationBatchSize));
            foreach (var companyId in cancelPending)
                await RunItemAsync(run, cancellationToken,
                    sp => sp.GetRequiredService<ISubscriptionService>().ExecutePendingProviderCancelAsync(companyId));
        }

        await FinishAsync(run);
        if (run.ItemsChecked > 0)
            _logger.LogInformation("Conciliação frequente: {Checked} verificados, {Changed} alterados, {Failed} com erro.",
                run.ItemsChecked, run.ItemsChanged, run.ItemsFailed);
        return run;
    }

    public async Task<PaymentReconciliationRun?> RunDailyAsync(CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        if (now.Hour < _settings.DailyRunHourUtc)
            return null;

        var run = await QueryAsync(sp => Billing(sp).TryStartDailyRunAsync(DateOnly.FromDateTime(now), now));
        if (run == null)
            return null;

        // Local (sempre, mesmo desligado): viradas pendentes — downgrade agendado vencido, Grátis, bloqueio.
        var due = await QueryAsync(sp => Subscriptions(sp).ListCompanyIdsDueForTurnoverAsync(now, _settings.ReconciliationBatchSize));
        foreach (var companyId in due)
            await RunItemAsync(run, cancellationToken, sp => sp.GetRequiredService<ISubscriptionService>().RunTurnoverAsync(companyId));

        if (await IsProviderEnabledAsync())
        {
            var paid = await QueryAsync(sp => Subscriptions(sp).ListCompanyIdsWithProviderSubscriptionAsync(int.MaxValue));
            foreach (var companyId in paid)
                await RunItemAsync(run, cancellationToken, async sp =>
                {
                    // Renovações sem registro (aviso de criação perdido) e cobranças abertas; depois valor/vencimento.
                    var applied = await sp.GetRequiredService<IPaymentEventService>().ReconcileOpenPaymentsAsync(companyId);
                    var realigned = await sp.GetRequiredService<ISubscriptionService>().ReconcileProviderSubscriptionAsync(companyId);
                    return applied || realigned;
                });

            // R-06: clientes ainda com e-mails/SMS do provedor ligados (criados antes da 008 ou desligamento que falhou).
            var pendingNotifications = await QueryAsync(sp =>
                Billing(sp).ListCompanyIdsWithProviderNotificationsPendingAsync(_settings.ReconciliationBatchSize));
            foreach (var companyId in pendingNotifications)
                await RunItemAsync(run, cancellationToken, sp =>
                    sp.GetRequiredService<ISubscriptionService>().EnsureProviderNotificationsDisabledAsync(companyId));
        }

        try
        {
            var removed = await QueryAsync(sp => Billing(sp).DeleteFrequentRunsBeforeAsync(now - RUN_RETENTION));
            if (removed > 0)
                _logger.LogInformation("Conciliação: {Removed} rodadas antigas removidas.", removed);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Conciliação: limpeza das rodadas antigas falhou ({ExceptionType}).", ex.GetType().Name);
        }

        await FinishAsync(run);
        _logger.LogInformation("Conciliação diária: {Checked} verificados, {Changed} alterados, {Failed} com erro.",
            run.ItemsChecked, run.ItemsChanged, run.ItemsFailed);
        return run;
    }

    /// <summary>Um item num escopo próprio; erro → contado e logado só pelo tipo, a rodada segue.</summary>
    private async Task RunItemAsync(PaymentReconciliationRun run, CancellationToken cancellationToken, Func<IServiceProvider, Task<bool>> item)
    {
        cancellationToken.ThrowIfCancellationRequested();
        run.ItemsChecked++;
        try
        {
            using var scope = _scopeFactory.CreateScope();
            if (await item(scope.ServiceProvider))
                run.ItemsChanged++;
        }
        catch (Exception ex)
        {
            run.ItemsFailed++;
            _logger.LogWarning("Conciliação: item com erro ({ExceptionType}); segue para o próximo.", ex.GetType().Name);
        }
    }

    private async Task<T> QueryAsync<T>(Func<IServiceProvider, Task<T>> query)
    {
        using var scope = _scopeFactory.CreateScope();
        return await query(scope.ServiceProvider);
    }

    private Task<bool> IsProviderEnabledAsync() =>
        QueryAsync(sp =>
        {
            var mode = sp.GetRequiredService<IPaymentGatewayAppService>().Mode;
            return Task.FromResult(mode is not (GatewayCodes.MODE_DISABLED or GatewayCodes.MODE_SIMULATED));
        });

    private async Task FinishAsync(PaymentReconciliationRun run)
    {
        run.FinishedAt = _clock.UtcNow;
        try
        {
            await QueryAsync(sp => Billing(sp).SaveReconciliationRunAsync(run));
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Conciliação: contadores da rodada não gravados ({ExceptionType}).", ex.GetType().Name);
        }
    }

    private static IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent, CompanySavedCard, PaymentReconciliationRun> Billing(IServiceProvider sp) =>
        sp.GetRequiredService<IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent, CompanySavedCard, PaymentReconciliationRun>>();

    private static ISubscriptionRepository<CompanySubscription, PlanChange> Subscriptions(IServiceProvider sp) =>
        sp.GetRequiredService<ISubscriptionRepository<CompanySubscription, PlanChange>>();
}
