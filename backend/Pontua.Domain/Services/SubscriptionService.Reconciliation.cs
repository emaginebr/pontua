using Microsoft.Extensions.Logging;
using Pontua.Domain.Enums;
using Pontua.Domain.Models;
using Pontua.DTO.Payments;
using Pontua.DTO.Plans;

namespace Pontua.Domain.Services;

/// <summary>
/// Operações da conciliação em segundo plano (008, R-05/R-07), cada uma chamada pelo
/// <see cref="PaymentReconciliationRunner"/> num escopo próprio. Chamadas ao provedor fora da transação; gravações com a
/// assinatura travada. Sem dados pessoais nem ids do provedor em log.
/// </summary>
public partial class SubscriptionService
{
    public async Task<bool> RunTurnoverAsync(long companyId)
    {
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var before = await _subscriptionRepository.GetAsync(companyId);
            var (end, plan, blockedAt) = (before?.CurrentPeriodEnd, before?.Plan, before?.BlockedAt);
            var subscription = await LockCurrentAsync(companyId); // aplica a virada pendente (EnsureCurrentAsync)
            await _unitOfWork.CommitAsync();
            return before == null || end != subscription.CurrentPeriodEnd || plan != subscription.Plan
                   || blockedAt != subscription.BlockedAt;
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }
    }

    public async Task<bool> ReconcileProviderSubscriptionAsync(long companyId)
    {
        if (IsSimulated || _paymentGateway.Mode == GatewayCodes.MODE_DISABLED)
            return false;
        var subscription = await _subscriptionRepository.GetAsync(companyId);
        var providerSubscription = subscription == null || subscription.ProviderCancelPendingAt != null || subscription.Plan == PlanCode.Free
            ? null
            : RealProviderSubscription(subscription);
        if (providerSubscription == null || subscription!.CurrentPeriodEnd == null || subscription.BillingPeriod == null)
            return false;

        var remote = await _paymentGateway.GetSubscriptionAsync(providerSubscription);
        if (remote == null || remote.Inactive)
        {
            _logger.LogWarning("Assinatura da empresa {CompanyId} inativa no provedor com plano pago no Pontua: conferir.", companyId);
            return false;
        }

        // Valor: preço cheio da próxima renovação — o destino do downgrade agendado (R-03), senão o cheio guardado depois do
        // crédito proporcional ou o preço do plano. Nunca o valor com crédito (008, R-03: renovações a preço cheio).
        var (renewalPlan, renewalPeriod) = RenewalTarget(subscription);
        var expectedAmount = subscription.ScheduledPlan is { } scheduled && scheduled != PlanCode.Free
            ? PlanCatalog.PriceCents(renewalPlan, renewalPeriod)
            : subscription.FullAmountCents ?? PlanCatalog.PriceCents(subscription.Plan, subscription.BillingPeriod.Value);
        // Vencimento: o próximo é o fim da vigência; já gerada a renovação, o provedor aponta para o ciclo seguinte.
        var company = await RequireCompanyAsync(companyId);
        var expectedDue = _companyClock.LocalDate(subscription.CurrentPeriodEnd.Value, company.TimeZone);
        var nextCycleDue = subscription.BillingPeriod == BillingPeriod.Yearly ? expectedDue.AddYears(1) : expectedDue.AddMonths(1);

        var update = new GatewaySubscriptionUpdate();
        var changed = false;
        if (remote.AmountCents != expectedAmount)
        {
            update.AmountCents = expectedAmount;
            changed = true;
        }

        if (remote.NextDueDate is { } due && (due < expectedDue || due > nextCycleDue))
        {
            update.NextDueDate = expectedDue;
            changed = true;
        }

        if (!changed)
            return false;

        await _paymentGateway.UpdateSubscriptionAsync(providerSubscription, update);
        _logger.LogInformation("Assinatura da empresa {CompanyId} realinhada no provedor (valor {AmountChanged}, vencimento {DueChanged}).",
            companyId, update.AmountCents != null, update.NextDueDate != null);
        return true;
    }

    public async Task<bool> ExecutePendingProviderCancelAsync(long companyId)
    {
        if (_paymentGateway.Mode is GatewayCodes.MODE_DISABLED or GatewayCodes.MODE_SIMULATED)
            return false;
        var subscription = await _subscriptionRepository.GetAsync(companyId);
        var pending = subscription?.ProviderCancelPendingAt == null ? null : subscription.ProviderSubscriptionId;

        if (pending != null && IsRealProviderId(pending))
            await _paymentGateway.CancelSubscriptionAsync(pending); // falha → o runner conta e tenta na próxima rodada

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var locked = await LockCurrentAsync(companyId);
            if (locked.ProviderCancelPendingAt == null)
            {
                await _unitOfWork.RollbackAsync();
                return false;
            }

            locked.ProviderCancelPendingAt = null;
            if (locked.ProviderSubscriptionId == pending)
            {
                locked.ProviderSubscriptionId = null;
                locked.CardBrand = null;
                locked.CardLast4 = null;
            }

            locked.UpdatedAt = _clock.UtcNow;
            await _subscriptionRepository.UpdateAsync(locked);
            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }

        _logger.LogInformation("Cancelamento pendente da assinatura da empresa {CompanyId} executado no provedor.", companyId);
        return true;
    }

    public async Task<bool> ResolveUnlinkedAttemptAsync(long paymentId)
    {
        var attempt = await _billingRepository.GetPaymentAsync(paymentId);
        if (attempt == null || !attempt.IsChangeAttempt || attempt.Status != PaymentStatus.Pending
            || !string.IsNullOrEmpty(attempt.ProviderPaymentId))
            return false;

        // Com assinatura no provedor: associa a 1ª cobrança dela e aplica pelo ponto único.
        if (IsRealProviderId(attempt.ProviderSubscriptionId) && _paymentGateway.Mode != GatewayCodes.MODE_DISABLED)
        {
            var first = (await _paymentGateway.ListSubscriptionPaymentsAsync(attempt.ProviderSubscriptionId!))
                .OrderBy(p => p.DueDate).FirstOrDefault();
            if (first == null)
                return false;

            await _unitOfWork.BeginTransactionAsync();
            try
            {
                await LockCurrentAsync(attempt.CompanyId);
                var locked = await _billingRepository.GetPaymentAsync(paymentId);
                if (locked == null || locked.Status != PaymentStatus.Pending || !string.IsNullOrEmpty(locked.ProviderPaymentId))
                {
                    await _unitOfWork.RollbackAsync();
                    return false;
                }

                locked.ProviderPaymentId = first.ProviderPaymentId;
                locked.CardBrand ??= first.CardBrand;
                locked.CardLast4 ??= first.CardLast4;
                locked.UpdatedAt = _clock.UtcNow;
                await _billingRepository.UpdatePaymentAsync(locked);
                await _unitOfWork.CommitAsync();
            }
            catch
            {
                await _unitOfWork.RollbackAsync();
                throw;
            }

            await _paymentEvents().ApplyAsync(first.ProviderPaymentId, attempt.ProviderSubscriptionId);
            return true;
        }

        // Sem assinatura no provedor: a tentativa foi interrompida antes da cobrança — encerra (libera nova tentativa).
        await CloseAttemptAsync(paymentId, PaymentStatus.Canceled, PAYMENT_UNAVAILABLE_REASON);
        _logger.LogWarning("Tentativa {PaymentId} da empresa {CompanyId} sem cobrança no provedor encerrada pela conciliação.",
            paymentId, attempt.CompanyId);
        return true;
    }
}
