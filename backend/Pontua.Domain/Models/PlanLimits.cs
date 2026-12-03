using Pontua.Domain.Enums;

namespace Pontua.Domain.Models;

/// <summary>
/// Limites efetivos (FR-017): mínimo entre o plano atual e o destino agendado; nulo = ilimitado.
/// <see cref="MembersLimitedBySchedule"/>/<see cref="TeamsLimitedBySchedule"/>/<see cref="PositionsLimitedBySchedule"/>
/// indicam que o limite vem da troca agendada.
/// </summary>
public sealed record PlanLimits(
    int? MaxTeams,
    int? MaxMembers,
    int? MaxPositions,
    PlanCode? ScheduledPlan = null,
    bool TeamsLimitedBySchedule = false,
    bool MembersLimitedBySchedule = false,
    bool PositionsLimitedBySchedule = false);
