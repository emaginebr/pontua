using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>
/// Resolve o <see cref="AccessContext"/> do usuário na empresa e aplica as regras de supervisão por equipe
/// (R-03; R-06 da 003).
/// </summary>
public class CompanyAccessPolicy : ICompanyAccessPolicy
{
    public const string NOT_SUPERVISED_MESSAGE = "Você não supervisiona este membro.";
    public const string TEAM_NOT_FOUND_MESSAGE = "Equipe não encontrada.";
    public const string NOT_TEAM_MANAGER_MESSAGE = "Você não gerencia esta equipe.";

    private readonly ICompanyRepository<Company> _companyRepository;
    private readonly IMemberRepository<Member, MemberPosition> _memberRepository;
    private readonly ITeamRepository<Team, TeamMember, TeamManager> _teamRepository;
    private readonly IScheduleRepository<Schedule> _scheduleRepository;
    private readonly ICompanyClock _companyClock;

    public CompanyAccessPolicy(
        ICompanyRepository<Company> companyRepository,
        IMemberRepository<Member, MemberPosition> memberRepository,
        ITeamRepository<Team, TeamMember, TeamManager> teamRepository,
        IScheduleRepository<Schedule> scheduleRepository,
        ICompanyClock companyClock)
    {
        _companyRepository = companyRepository;
        _memberRepository = memberRepository;
        _teamRepository = teamRepository;
        _scheduleRepository = scheduleRepository;
        _companyClock = companyClock;
    }

    public async Task<AccessContext> GetContextAsync(long companyId, long userId)
    {
        var company = await _companyRepository.GetByIdAsync(companyId);
        if (company == null)
            return new AccessContext { CompanyId = companyId, UserId = userId };

        var member = await _memberRepository.GetByCompanyAndUserAsync(companyId, userId);
        if (member == null || !member.IsActive)
        {
            return new AccessContext
            {
                CompanyId = companyId,
                UserId = userId,
                MemberId = member?.MemberId
            };
        }

        var managedTeamIds = await _teamRepository.ListManagedTeamIdsAsync(member.MemberId);
        var teamIds = await _teamRepository.ListTeamIdsAsync(member.MemberId);

        // Cargo sem ponto (R-01): a versão do cargo vigente hoje decide; a jornada própria não altera isso.
        var today = _companyClock.TodayLocal(company.TimeZone);
        var positionId = await _memberRepository.GetPositionIdOnAsync(member.MemberId, today);
        var recordsPunches = positionId == null
            || await _scheduleRepository.PositionRecordsPunchesOnAsync(positionId.Value, today);

        return new AccessContext
        {
            CompanyId = companyId,
            UserId = userId,
            MemberId = member.MemberId,
            IsActive = true,
            IsOwner = company.OwnerUserId == userId,
            ManagedTeamIds = managedTeamIds.Distinct().ToList(),
            TeamIds = teamIds.Distinct().ToList(),
            RecordsPunchesToday = recordsPunches
        };
    }

    public async Task<AccessContext> RequireMemberAsync(long companyId, long userId)
    {
        var context = await GetContextAsync(companyId, userId);
        context.RequireMember();
        return context;
    }

    public async Task<AccessContext> RequireOwnerAsync(long companyId, long userId)
    {
        var context = await GetContextAsync(companyId, userId);
        context.RequireOwner();
        return context;
    }

    public async Task RequireCanSuperviseAsync(AccessContext context, long targetMemberId)
    {
        if (!await CanSuperviseAsync(context, targetMemberId))
            throw new ForbiddenException(NOT_SUPERVISED_MESSAGE);
    }

    public async Task<bool> CanSuperviseAsync(AccessContext context, long targetMemberId)
    {
        await RequireTargetAsync(context, targetMemberId);
        return await CanSuperviseExistingAsync(context, targetMemberId);
    }

    public async Task<IReadOnlySet<long>?> SupervisedMemberIdsAsync(AccessContext context)
    {
        context.RequireMember();
        if (context.IsOwner)
            return null;
        if (!context.ManagesTeams)
            return new HashSet<long>();

        return (await _teamRepository.ListActiveCollaboratorsAsync(context.ManagedTeamIds))
            .Select(tm => tm.MemberId)
            .ToHashSet();
    }

    public async Task<Team> RequireManagesTeamAsync(AccessContext context, long teamId)
    {
        context.RequireMember();
        var team = await _teamRepository.GetByIdAsync(context.CompanyId, teamId)
            ?? throw new NotFoundException(TEAM_NOT_FOUND_MESSAGE);
        if (!context.IsOwner && !context.ManagedTeamIds.Contains(teamId))
            throw new ForbiddenException(NOT_TEAM_MANAGER_MESSAGE);
        return team;
    }

    public async Task<bool> CanChangePositionAsync(AccessContext context, long targetMemberId)
    {
        var target = await RequireTargetAsync(context, targetMemberId);
        if (context.IsOwner)
            return true;
        if (targetMemberId == context.MemberId)
            return false;

        var company = await _companyRepository.GetByIdAsync(context.CompanyId);
        if (company == null || target.UserId == company.OwnerUserId)
            return false;
        if (!await CanSuperviseExistingAsync(context, targetMemberId))
            return false;

        // Outro gerente de uma equipe que o chamador também gerencia não tem o cargo trocado por ele (FR-014).
        var targetManagedTeams = await _teamRepository.ListManagedTeamIdsAsync(targetMemberId);
        return !targetManagedTeams.Any(context.ManagedTeamIds.Contains);
    }

    private async Task<bool> CanSuperviseExistingAsync(AccessContext context, long targetMemberId)
    {
        if (context.IsOwner)
            return true;
        if (!context.ManagesTeams)
            return false;
        return await _teamRepository.IsCollaboratorOfAnyAsync(targetMemberId, context.ManagedTeamIds);
    }

    private async Task<Member> RequireTargetAsync(AccessContext context, long targetMemberId)
    {
        context.RequireMember();
        return await _memberRepository.GetByIdAsync(context.CompanyId, targetMemberId)
            ?? throw new NotFoundException(MemberService.MEMBER_NOT_FOUND_MESSAGE);
    }
}
