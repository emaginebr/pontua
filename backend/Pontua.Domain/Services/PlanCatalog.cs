using Pontua.Domain.Enums;
using Pontua.Domain.Models;
using Pontua.DTO.Plans;

namespace Pontua.Domain.Services;

/// <summary>
/// Catálogo fixo de planos (R-01, data-model.md › Catálogo) e as contas puras sobre ele: limites efetivos (FR-017),
/// limite excedido (FR-013) e a diferença para caber num plano de destino (FR-018).
/// </summary>
public static class PlanCatalog
{
    public static readonly PlanDefinition Free = new(PlanCode.Free, "Grátis", 0, 10, 3, 0, 0);
    public static readonly PlanDefinition Team = new(PlanCode.Team, "Equipe", 5, 30, 10, 3990, 39900);
    public static readonly PlanDefinition Business = new(PlanCode.Business, "Empresa", 15, 100, 25, 9990, 95900);
    public static readonly PlanDefinition Unlimited = new(PlanCode.Unlimited, "Ilimitado", null, null, null, 24990, 224900);

    /// <summary>Os 4 planos na ordem (Grátis → Ilimitado).</summary>
    public static readonly IReadOnlyList<PlanDefinition> All = new[] { Free, Team, Business, Unlimited };

    public static PlanDefinition Get(PlanCode code) =>
        All.FirstOrDefault(p => p.Code == code) ?? throw new ArgumentOutOfRangeException(nameof(code), code, "Plano desconhecido.");

    /// <summary>Valor de um período do plano em centavos (0 no Grátis ou sem periodicidade).</summary>
    public static int PriceCents(PlanCode code, BillingPeriod? period) => Get(code).PriceCents(period);

    /// <summary><c>free</c>, <c>team</c>, <c>business</c>, <c>unlimited</c>.</summary>
    public static string CodeOf(PlanCode code) => ApiText.Of(code);

    /// <summary><c>monthly</c>, <c>yearly</c> ou nulo.</summary>
    public static string? CodeOf(BillingPeriod? period) => ApiText.Of(period);

    /// <summary>Código do JSON → <see cref="PlanCode"/> (sem diferenciar maiúsculas); inválido → nulo.</summary>
    public static PlanCode? ParsePlan(string? value)
    {
        var normalized = value?.Trim().ToLowerInvariant();
        return All.Select(p => (PlanCode?)p.Code).FirstOrDefault(c => CodeOf(c!.Value) == normalized);
    }

    /// <summary>Código do JSON → <see cref="BillingPeriod"/> (sem diferenciar maiúsculas); inválido → nulo.</summary>
    public static BillingPeriod? ParseBillingPeriod(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        PlanCodes.MONTHLY => BillingPeriod.Monthly,
        PlanCodes.YEARLY => BillingPeriod.Yearly,
        _ => null
    };

    /// <summary>Limites efetivos: mínimo entre o plano atual e o destino agendado (FR-017); nulo = ilimitado.</summary>
    public static PlanLimits EffectiveLimits(CompanySubscription subscription)
    {
        var current = Get(subscription.Plan);
        if (subscription.ScheduledPlan == null)
            return new PlanLimits(current.MaxTeams, current.MaxMembers, current.MaxPositions);

        var scheduled = Get(subscription.ScheduledPlan.Value);
        return new PlanLimits(
            Min(current.MaxTeams, scheduled.MaxTeams),
            Min(current.MaxMembers, scheduled.MaxMembers),
            Min(current.MaxPositions, scheduled.MaxPositions),
            scheduled.Code,
            TeamsLimitedBySchedule: IsStricter(scheduled.MaxTeams, current.MaxTeams),
            MembersLimitedBySchedule: IsStricter(scheduled.MaxMembers, current.MaxMembers),
            PositionsLimitedBySchedule: IsStricter(scheduled.MaxPositions, current.MaxPositions));
    }

    /// <summary>Uso acima dos limites do plano (membros, equipes ou cargos; convites não contam) — FR-013.</summary>
    public static bool IsOverLimit(PlanDefinition plan, PlanUsage usage) =>
        (plan.MaxMembers != null && usage.Members > plan.MaxMembers) ||
        (plan.MaxTeams != null && usage.Teams > plan.MaxTeams) ||
        (plan.MaxPositions != null && usage.Positions > plan.MaxPositions);

    /// <summary>
    /// Diferença para caber em <paramref name="target"/> (FR-018): equipes a excluir, cargos a excluir ou arquivar e
    /// colaboradores a desativar (contando as vagas reservadas em convites, que também podem ser revogados).
    /// </summary>
    public static DowngradeGapInfo Gap(PlanDefinition target, PlanUsage usage) => new()
    {
        TeamsToRemove = target.MaxTeams == null ? 0 : Math.Max(0, usage.Teams - target.MaxTeams.Value),
        PositionsToRemove = target.MaxPositions == null ? 0 : Math.Max(0, usage.Positions - target.MaxPositions.Value),
        MembersToDeactivate = target.MaxMembers == null
            ? 0
            : Math.Max(0, usage.Members + usage.ReservedSeats - target.MaxMembers.Value),
        SeatsInInvitations = usage.ReservedSeats
    };

    public static PlanCatalogItem ToItem(PlanDefinition plan) => new()
    {
        Code = CodeOf(plan.Code),
        Name = plan.Name,
        Order = plan.Order,
        MaxTeams = plan.MaxTeams,
        MaxMembers = plan.MaxMembers,
        MaxPositions = plan.MaxPositions,
        MonthlyCents = plan.MonthlyCents,
        YearlyCents = plan.YearlyCents,
        YearlyDiscountPercent = plan.YearlyDiscountPercent
    };

    private static int? Min(int? a, int? b) => a == null ? b : b == null ? a : Math.Min(a.Value, b.Value);

    private static bool IsStricter(int? candidate, int? reference) =>
        candidate != null && (reference == null || candidate < reference);
}
