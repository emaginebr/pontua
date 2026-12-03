using FluentValidation;
using Microsoft.Extensions.Logging;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Validators;
using Pontua.DTO.Payments;
using Pontua.DTO.Plans;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>
/// Assinatura da empresa (004): catálogo e uso (R-01/R-06), troca de plano pelo responsável (FR-014 a FR-019),
/// virada de período preguiçosa sem job (R-03) e histórico (FR-004). Toda alteração roda numa transação com a linha de
/// <c>company_subscriptions</c> travada (R-04); a cobrança passa por <see cref="IPaymentGatewayAppService"/> (R-08).
/// </summary>
public class SubscriptionService : ISubscriptionService
{
    public const int HISTORY_LIMIT = 50;

    /// <summary>Salvaguarda do laço da virada de período (um passo por período vencido).</summary>
    public const int MAX_PERIOD_STEPS = 1200;

    public const string SAME_PLAN_MESSAGE = "Este já é o seu plano.";
    public const string PAYMENT_DECLINED_MESSAGE = "Pagamento não aprovado. Tente novamente.";

    private readonly ISubscriptionRepository<CompanySubscription, PlanChange> _subscriptionRepository;
    private readonly ICompanyRepository<Company> _companyRepository;
    private readonly IUserRepository<User> _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICompanyAccessPolicy _accessPolicy;
    private readonly ICompanyClock _companyClock;
    private readonly IClock _clock;
    private readonly IPaymentGatewayAppService _paymentGateway;
    private readonly IValidator<PlanChangeInsertInfo> _changeValidator;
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
        IValidator<PlanChangeInsertInfo> changeValidator,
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
        _changeValidator = changeValidator;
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
        var steps = 0;
        while (subscription.IsDue(utcNow) && steps++ < MAX_PERIOD_STEPS)
        {
            var periodEnd = subscription.CurrentPeriodEnd!.Value;
            if (subscription.HasScheduledChange)
                await ApplyScheduledChangeAsync(subscription, periodEnd);
            else
                await RenewAsync(subscription, periodEnd);
        }

        if (steps == 0)
            return false;

        subscription.UpdatedAt = utcNow;
        await _subscriptionRepository.UpdateAsync(subscription);
        _logger.LogInformation("Virada de período da empresa {CompanyId}: {Steps} passo(s); plano {Plan} até {PeriodEnd}.",
            subscription.CompanyId, steps, subscription.Plan, subscription.CurrentPeriodEnd);
        return true;
    }

    /// <summary>Aplica a troca agendada no fim do período (FR-019): Grátis sem cobrança; plano pago cobra o destino.</summary>
    private async Task ApplyScheduledChangeAsync(CompanySubscription subscription, DateTime at)
    {
        var target = subscription.ScheduledPlan!.Value;
        var targetPeriod = target == PlanCode.Free ? null : subscription.ScheduledBillingPeriod ?? subscription.BillingPeriod;
        var (fromPlan, fromPeriod) = (subscription.Plan, subscription.BillingPeriod);
        subscription.ClearScheduledChange();

        if (target == PlanCode.Free)
        {
            subscription.StartPeriod(PlanCode.Free, null, at);
            await RecordAsync(subscription.CompanyId, PlanChangeKind.DowngradeApplied, fromPlan, fromPeriod,
                PlanCode.Free, null, 0, PaymentResult.NotApplicable, null, null, at);
            return;
        }

        var (payment, amount) = await ChargeAsync(subscription.CompanyId, target, targetPeriod!.Value);
        await RecordAsync(subscription.CompanyId, PlanChangeKind.DowngradeApplied, fromPlan, fromPeriod,
            target, targetPeriod, amount, payment.Approved ? PaymentResult.Approved : PaymentResult.Declined,
            payment.Reference, null, at);

        if (payment.Approved)
            subscription.StartPeriod(target, targetPeriod, at);
        else
            await FallBackAfterDeclineAsync(subscription, at, recordExtension: true);
    }

    /// <summary>Renova pela mesma periodicidade (FR-022) a partir do fim do período anterior.</summary>
    private async Task RenewAsync(CompanySubscription subscription, DateTime at)
    {
        var (plan, period) = (subscription.Plan, subscription.BillingPeriod!.Value);
        var (payment, amount) = await ChargeAsync(subscription.CompanyId, plan, period);
        await RecordAsync(subscription.CompanyId, PlanChangeKind.Renewal, plan, period, plan, period, amount,
            payment.Approved ? PaymentResult.Approved : PaymentResult.Declined, payment.Reference, null, at);

        if (payment.Approved)
            subscription.StartPeriod(plan, period, at);
        else
            await FallBackAfterDeclineAsync(subscription, at, recordExtension: false);
    }

    /// <summary>
    /// Cobrança recusada na virada (FR-019): vai para o Grátis se a empresa couber nele; senão segue no plano atual por
    /// mais um período (nada é desativado automaticamente, FR-018).
    /// </summary>
    private async Task FallBackAfterDeclineAsync(CompanySubscription subscription, DateTime at, bool recordExtension)
    {
        var (plan, period) = (subscription.Plan, subscription.BillingPeriod);
        var usage = await GetUsageAsync(subscription.CompanyId);
        if (PlanCatalog.Gap(PlanCatalog.Free, usage).Fits)
        {
            subscription.StartPeriod(PlanCode.Free, null, at);
            await RecordAsync(subscription.CompanyId, PlanChangeKind.DowngradeApplied, plan, period,
                PlanCode.Free, null, 0, PaymentResult.NotApplicable, null, null, at);
            return;
        }

        subscription.StartPeriod(plan, period, at);
        if (recordExtension)
            await RecordAsync(subscription.CompanyId, PlanChangeKind.Renewal, plan, period, plan, period, 0,
                PaymentResult.NotApplicable, null, null, at);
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

    public async Task<CompanyPlanSummary> GetSummaryAsync(long companyId)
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
            ScheduledChange = ToScheduledInfo(subscription, company.TimeZone)
        };
    }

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

        string result;
        PlanLimitException? declined = null;
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var now = _clock.UtcNow;
            var subscription = await LockCurrentAsync(companyId);
            if (subscription.Plan == target && subscription.BillingPeriod == targetPeriod)
                throw new Exceptions.ValidationException("plan", SAME_PLAN_MESSAGE);

            if (IsImmediate(subscription, target, targetPeriod))
            {
                declined = await ApplyNowAsync(subscription, target, targetPeriod!.Value, userId, now);
                result = PlanCodes.RESULT_APPLIED;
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

        if (declined != null)
            throw declined;
        return new PlanChangeResult { Result = result, Overview = await BuildOverviewAsync(companyId, canManage: true) };
    }

    public async Task CancelScheduledAsync(long companyId, long userId)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);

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

    /// <summary>Cobra e aplica já; recusado não muda a assinatura e devolve a exceção a lançar após o commit.</summary>
    private async Task<PlanLimitException?> ApplyNowAsync(
        CompanySubscription subscription, PlanCode target, BillingPeriod targetPeriod, long userId, DateTime now)
    {
        var kind = target > subscription.Plan ? PlanChangeKind.Upgrade : PlanChangeKind.PeriodChange;
        var (fromPlan, fromPeriod) = (subscription.Plan, subscription.BillingPeriod);
        var (payment, amount) = await ChargeAsync(subscription.CompanyId, target, targetPeriod);
        await RecordAsync(subscription.CompanyId, kind, fromPlan, fromPeriod, target, targetPeriod, amount,
            payment.Approved ? PaymentResult.Approved : PaymentResult.Declined, payment.Reference, userId, now);

        if (!payment.Approved)
        {
            _logger.LogInformation("Pagamento recusado na troca da empresa {CompanyId} para {Plan}/{Period} pelo usuário {UserId}.",
                subscription.CompanyId, target, targetPeriod, userId);
            return new PlanLimitException(PlanLimitException.PAYMENT_DECLINED, PAYMENT_DECLINED_MESSAGE);
        }

        // Um upgrade cancela a troca agendada (FR-017a) e a vigência recomeça agora (FR-016).
        subscription.ClearScheduledChange();
        subscription.StartPeriod(target, targetPeriod, now);
        subscription.UpdatedAt = now;
        await _subscriptionRepository.UpdateAsync(subscription);
        _logger.LogInformation("Empresa {CompanyId} passou de {FromPlan}/{FromPeriod} para {Plan}/{Period} ({Kind}) pelo usuário {UserId}.",
            subscription.CompanyId, fromPlan, fromPeriod, target, targetPeriod, kind, userId);
        return null;
    }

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
        if (current != null && !current.IsDue(_clock.UtcNow))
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
                ScheduledChange = ToScheduledInfo(subscription, company.TimeZone)
            },
            Usage = ToUsageInfo(usage),
            Limits = ToLimitsInfo(limits),
            OverLimit = PlanCatalog.IsOverLimit(PlanCatalog.Get(subscription.Plan), usage),
            CanManage = canManage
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

    private async Task<(PaymentResponse Payment, int AmountCents)> ChargeAsync(long companyId, PlanCode plan, BillingPeriod period)
    {
        var amount = PlanCatalog.PriceCents(plan, period);
        var payment = await _paymentGateway.ChargeAsync(new PaymentRequest
        {
            CompanyId = companyId,
            Plan = PlanCatalog.CodeOf(plan),
            BillingPeriod = PlanCatalog.CodeOf(period)!,
            AmountCents = amount
        });
        return (payment, amount);
    }

    private Task<PlanChange> RecordAsync(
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
        DateTime? effectiveAt = null) =>
        _subscriptionRepository.InsertChangeAsync(new PlanChange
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
            EffectiveAt = effectiveAt
        });

    private async Task<Company> RequireCompanyAsync(long companyId) =>
        await _companyRepository.GetByIdAsync(companyId)
        ?? throw new NotFoundException(AccessContext.COMPANY_NOT_FOUND_MESSAGE);
}
