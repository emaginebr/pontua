using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>
/// Limites do plano nas ações que aumentam o uso (data-model.md › Regras de checagem, FR-007 a FR-010). Roda dentro
/// da transação do serviço chamador com a assinatura travada (R-04): aceites e convites simultâneos são serializados por
/// empresa e nunca ultrapassam o limite (SC-001).
/// </summary>
public class PlanLimitGuard : IPlanLimitGuard
{
    public const string TEAMS_NOT_ALLOWED_MESSAGE = "Seu plano não permite criar equipes.";
    public const string TEAMS_LIMIT_MESSAGE = "Seu plano permite até {0} equipes.";
    public const string TEAMS_SCHEDULED_NOT_ALLOWED_MESSAGE = "A troca agendada para o plano {0} não permite criar equipes.";
    public const string TEAMS_SCHEDULED_LIMIT_MESSAGE = "A troca agendada para o plano {0} permite até {1} equipes.";
    public const string MEMBERS_LIMIT_MESSAGE = "Seu plano permite até {0} colaboradores.";
    public const string MEMBERS_SCHEDULED_LIMIT_MESSAGE = "A troca agendada para o plano {0} permite até {1} colaboradores.";
    public const string POSITIONS_LIMIT_MESSAGE = "Seu plano permite até {0} cargos.";
    public const string POSITIONS_SCHEDULED_LIMIT_MESSAGE = "A troca agendada para o plano {0} permite até {1} cargos.";
    public const string ACCEPT_LIMIT_MESSAGE =
        "Esta empresa atingiu o limite de colaboradores do plano. Fale com o responsável da empresa.";
    public const string INVITATION_USED_MESSAGE = "Este convite já foi usado por todas as pessoas previstas.";

    private readonly ISubscriptionService _subscriptionService;
    private readonly ISubscriptionRepository<CompanySubscription, PlanChange> _subscriptionRepository;
    private readonly IInvitationRepository<Invitation> _invitationRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public PlanLimitGuard(
        ISubscriptionService subscriptionService,
        ISubscriptionRepository<CompanySubscription, PlanChange> subscriptionRepository,
        IInvitationRepository<Invitation> invitationRepository,
        IUnitOfWork unitOfWork,
        IClock clock)
    {
        _subscriptionService = subscriptionService;
        _subscriptionRepository = subscriptionRepository;
        _invitationRepository = invitationRepository;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    public async Task EnsureCanAddTeamAsync(long companyId)
    {
        var limits = await LockLimitsAsync(companyId);
        if (limits.MaxTeams == null)
            return;

        var teams = await _subscriptionRepository.CountActiveTeamsAsync(companyId);
        if (teams >= limits.MaxTeams.Value)
            throw new PlanLimitException(PlanLimitException.PLAN_LIMIT_TEAMS, TeamsMessage(limits));
    }

    public async Task EnsureCanAddMembersAsync(long companyId, int seats)
    {
        var limits = await LockLimitsAsync(companyId);
        if (limits.MaxMembers == null)
            return;

        var members = await _subscriptionRepository.CountActiveMembersAsync(companyId);
        var reserved = await _subscriptionRepository.SumReservedSeatsAsync(companyId, _clock.UtcNow);
        if (members + reserved + seats > limits.MaxMembers.Value)
            throw new PlanLimitException(PlanLimitException.PLAN_LIMIT_MEMBERS, MembersMessage(limits));
    }

    public async Task EnsureCanAddPositionAsync(long companyId)
    {
        var limits = await LockLimitsAsync(companyId);
        if (limits.MaxPositions == null)
            return;

        var positions = await _subscriptionRepository.CountActivePositionsAsync(companyId);
        if (positions >= limits.MaxPositions.Value)
            throw new PlanLimitException(PlanLimitException.PLAN_LIMIT_POSITIONS, PositionsMessage(limits));
    }

    public async Task EnsureCanAcceptAsync(long companyId, Invitation invitation)
    {
        var limits = await LockLimitsAsync(companyId);

        // Relido sob a trava: aceites concorrentes já confirmados aparecem aqui (READ COMMITTED).
        invitation.AcceptedCount = await _invitationRepository.GetAcceptedCountAsync(invitation.InvitationId);
        if (invitation.IsExhausted)
            throw new BusinessRuleException(INVITATION_USED_MESSAGE);
        if (limits.MaxMembers == null)
            return;

        // As vagas do próprio convite já estavam reservadas: só falha se a empresa perdeu vaga por outro motivo.
        var members = await _subscriptionRepository.CountActiveMembersAsync(companyId);
        var otherReserved = await _subscriptionRepository.SumReservedSeatsAsync(companyId, _clock.UtcNow, invitation.InvitationId);
        if (members + otherReserved + 1 > limits.MaxMembers.Value)
            throw new PlanLimitException(PlanLimitException.PLAN_LIMIT_MEMBERS, ACCEPT_LIMIT_MESSAGE);
    }

    public static string TeamsMessage(PlanLimits limits)
    {
        var max = limits.MaxTeams ?? 0;
        if (limits.TeamsLimitedBySchedule && limits.ScheduledPlan != null)
        {
            var name = PlanCatalog.Get(limits.ScheduledPlan.Value).Name;
            return max == 0
                ? string.Format(TEAMS_SCHEDULED_NOT_ALLOWED_MESSAGE, name)
                : string.Format(TEAMS_SCHEDULED_LIMIT_MESSAGE, name, max);
        }

        return max == 0 ? TEAMS_NOT_ALLOWED_MESSAGE : string.Format(TEAMS_LIMIT_MESSAGE, max);
    }

    public static string MembersMessage(PlanLimits limits)
    {
        var max = limits.MaxMembers ?? 0;
        if (limits.MembersLimitedBySchedule && limits.ScheduledPlan != null)
            return string.Format(MEMBERS_SCHEDULED_LIMIT_MESSAGE, PlanCatalog.Get(limits.ScheduledPlan.Value).Name, max);
        return string.Format(MEMBERS_LIMIT_MESSAGE, max);
    }

    public static string PositionsMessage(PlanLimits limits)
    {
        var max = limits.MaxPositions ?? 0;
        if (limits.PositionsLimitedBySchedule && limits.ScheduledPlan != null)
            return string.Format(POSITIONS_SCHEDULED_LIMIT_MESSAGE, PlanCatalog.Get(limits.ScheduledPlan.Value).Name, max);
        return string.Format(POSITIONS_LIMIT_MESSAGE, max);
    }

    private async Task<PlanLimits> LockLimitsAsync(long companyId)
    {
        if (!_unitOfWork.HasActiveTransaction)
            throw new InvalidOperationException("A checagem de limite do plano exige uma transação aberta (R-04).");
        var subscription = await _subscriptionService.LockCurrentAsync(companyId);
        return _subscriptionService.EffectiveLimits(subscription);
    }
}
