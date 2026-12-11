using Pontua.Domain.Enums;
using Pontua.Domain.Models;
using Pontua.Domain.Validators;
using Pontua.DTO.Plans;

namespace Pontua.Domain.Services;

/// <summary>
/// Crédito proporcional (008, research R-03; US7): a cotação usada no <c>POST plan/change</c> (sempre recalculada no
/// servidor) e a prévia <c>GET plan/preview</c>, só informativa.
/// </summary>
public partial class SubscriptionService
{
    /// <summary>
    /// Cotação da troca imediata para <paramref name="target"/>/<paramref name="period"/> a partir da assinatura
    /// <paramref name="current"/>: preço cheio menos o crédito dos dias não usados, pago pela cobrança confirmada que abriu
    /// a vigência (Grátis, bloqueada ou sem essa cobrança → sem crédito). Datas em Brasília.
    /// </summary>
    private async Task<ProrationQuote> QuoteAsync(CompanySubscription current, PlanCode target, BillingPeriod period)
    {
        var list = PlanCatalog.PriceCents(target, period);
        var minimum = _paymentsSettings.MinimumChargeCents;
        if (current.Plan == PlanCode.Free || current.CurrentPeriodEnd == null)
            return ProrationQuote.NoCredit(list, minimum);

        var opening = current.IsBlocked
            ? null
            : await _billingRepository.GetConfirmedPaymentOpeningPeriodAsync(current.CompanyId, current.CurrentPeriodStart);
        return ProrationCalculator.Compute(
            opening?.AmountCents ?? 0,
            _companyClock.LocalDate(current.CurrentPeriodStart, PaymentMapper.BRASILIA_TIME_ZONE),
            _companyClock.LocalDate(current.CurrentPeriodEnd.Value, PaymentMapper.BRASILIA_TIME_ZONE),
            BrasiliaToday(),
            list,
            minimum,
            current.IsBlocked);
    }

    public async Task<PlanPreviewInfo> PreviewAsync(long companyId, long userId, string? plan, string? billingPeriod)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        await _changeValidator.EnsureValidAsync(new PlanChangeInsertInfo { Plan = plan, BillingPeriod = billingPeriod });

        var target = PlanCatalog.ParsePlan(plan)!.Value;
        var targetPeriod = target == PlanCode.Free ? null : PlanCatalog.ParseBillingPeriod(billingPeriod);
        var current = await GetCurrentAsync(companyId);
        EnsureNotSamePlan(current, target, targetPeriod);
        var company = await RequireCompanyAsync(companyId);
        var minimum = _paymentsSettings.MinimumChargeCents;

        // Grátis: agendado para o fim da vigência (bloqueada: vale já, sem cobrança).
        if (target == PlanCode.Free)
            return new PlanPreviewInfo
            {
                ChangeKind = PlanPreviewInfo.KIND_FREE,
                EffectiveAt = current.IsBlocked ? PlanPreviewInfo.EFFECTIVE_ON_PAYMENT : PlanPreviewInfo.EFFECTIVE_SCHEDULED,
                EffectiveDate = current.IsBlocked || current.CurrentPeriodEnd == null
                    ? null
                    : _companyClock.LocalDate(current.CurrentPeriodEnd.Value, company.TimeZone)
            };

        if (IsImmediate(current, target, targetPeriod))
        {
            var quote = await QuoteAsync(current, target, targetPeriod!.Value);
            return new PlanPreviewInfo
            {
                ChangeKind = current.Plan == PlanCode.Free
                    ? PlanPreviewInfo.KIND_CONTRACT
                    : target == current.Plan ? PlanPreviewInfo.KIND_PERIOD_CHANGE : PlanPreviewInfo.KIND_UPGRADE,
                ListAmountCents = quote.ListAmountCents,
                ProrationCreditCents = quote.ProrationCreditCents,
                ProrationDays = quote.ProrationDays,
                TotalAmountCents = quote.TotalAmountCents,
                MinimumApplied = quote.MinimumApplied,
                EffectiveAt = PlanPreviewInfo.EFFECTIVE_ON_PAYMENT,
                // As renovações voltam ao preço cheio (FR-027); a vigência nova começa na confirmação.
                NextChargeAmountCents = quote.ListAmountCents,
                NextChargeDate = BrasiliaToday().AddMonths((int)targetPeriod.Value)
            };
        }

        // Redução (plano menor ou anual → mensal): agendada, sem cobrança agora.
        var list = PlanCatalog.PriceCents(target, targetPeriod);
        var effectiveDate = current.CurrentPeriodEnd == null
            ? (DateOnly?)null
            : _companyClock.LocalDate(current.CurrentPeriodEnd.Value, company.TimeZone);
        return new PlanPreviewInfo
        {
            ChangeKind = PlanPreviewInfo.KIND_DOWNGRADE,
            ListAmountCents = list,
            TotalAmountCents = 0,
            MinimumApplied = false,
            EffectiveAt = PlanPreviewInfo.EFFECTIVE_SCHEDULED,
            EffectiveDate = effectiveDate,
            NextChargeAmountCents = Math.Max(list, minimum),
            NextChargeDate = effectiveDate
        };
    }
}
