using FluentValidation;
using Microsoft.Extensions.Logging;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Validators;
using Pontua.DTO.Positions;
using Pontua.DTO.Regions;
using Pontua.DTO.Teams;
using Pontua.Infra.Interfaces.Repository;
using ValidationException = Pontua.Domain.Exceptions.ValidationException;

namespace Pontua.Domain.Services;

/// <summary>
/// Equipes (R-04 da 003): CRUD pelo responsável, colaboradores pelo responsável ou pelo gerente da equipe e gerentes
/// só pelo responsável. Vínculos e equipes usam remoção lógica (FR-017: quem e quando).
/// </summary>
public class TeamService : ITeamService
{
    public const int CANDIDATES_LIMIT = 50;
    public const string LIST_FORBIDDEN_MESSAGE = "Somente o responsável ou um gerente de equipe pode ver as equipes.";
    public const string DUPLICATE_NAME_MESSAGE = "Já existe uma equipe com este nome.";
    public const string INACTIVE_COLLABORATOR_MESSAGE = "Não é possível incluir um membro inativo na equipe.";
    public const string INACTIVE_MANAGER_MESSAGE = "Não é possível designar um membro inativo como gerente.";
    public const string ALREADY_COLLABORATOR_MESSAGE = "O membro já é colaborador desta equipe.";
    public const string REGION_NOT_FOUND_MESSAGE = "Região não encontrada nesta empresa.";
    public const string ALREADY_MANAGER_MESSAGE = "O membro já é gerente desta equipe.";

    private readonly ITeamRepository<Team, TeamMember, TeamManager> _teamRepository;
    private readonly IMemberRepository<Member, MemberPosition> _memberRepository;
    private readonly IInvitationRepository<Invitation> _invitationRepository;
    private readonly ICompanyRepository<Company> _companyRepository;
    private readonly IUserRepository<User> _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICompanyAccessPolicy _accessPolicy;
    private readonly IPlanLimitGuard _planLimitGuard;
    private readonly ICompanyClock _companyClock;
    private readonly IClock _clock;
    private readonly IValidator<TeamInsertInfo> _insertValidator;
    private readonly IValidator<TeamUpdateInfo> _updateValidator;
    private readonly IValidator<TeamMembersAddInfo> _membersValidator;
    private readonly IValidator<TeamManagerAddInfo> _managerValidator;
    private readonly ILogger<TeamService> _logger;

    private readonly IRegionRepository<Region> _regionRepository;

    public TeamService(
        ITeamRepository<Team, TeamMember, TeamManager> teamRepository,
        IMemberRepository<Member, MemberPosition> memberRepository,
        IInvitationRepository<Invitation> invitationRepository,
        ICompanyRepository<Company> companyRepository,
        IUserRepository<User> userRepository,
        IUnitOfWork unitOfWork,
        ICompanyAccessPolicy accessPolicy,
        IPlanLimitGuard planLimitGuard,
        ICompanyClock companyClock,
        IClock clock,
        IValidator<TeamInsertInfo> insertValidator,
        IValidator<TeamUpdateInfo> updateValidator,
        IValidator<TeamMembersAddInfo> membersValidator,
        IValidator<TeamManagerAddInfo> managerValidator,
        ILogger<TeamService> logger,
        IRegionRepository<Region> regionRepository)
    {
        _regionRepository = regionRepository;
        _teamRepository = teamRepository;
        _memberRepository = memberRepository;
        _invitationRepository = invitationRepository;
        _companyRepository = companyRepository;
        _userRepository = userRepository;
        _unitOfWork = unitOfWork;
        _accessPolicy = accessPolicy;
        _planLimitGuard = planLimitGuard;
        _companyClock = companyClock;
        _clock = clock;
        _insertValidator = insertValidator;
        _updateValidator = updateValidator;
        _membersValidator = membersValidator;
        _managerValidator = managerValidator;
        _logger = logger;
    }

    // ---------- Consultas ----------

    public async Task<List<TeamInfo>> ListAsync(long companyId, long userId)
    {
        var access = await _accessPolicy.RequireMemberAsync(companyId, userId);
        List<Team> teams;
        if (access.IsOwner)
            teams = await _teamRepository.ListByCompanyAsync(companyId);
        else if (access.ManagesTeams)
            teams = await _teamRepository.ListByIdsAsync(access.ManagedTeamIds);
        else
            throw new ForbiddenException(LIST_FORBIDDEN_MESSAGE);

        return await ToInfosAsync(companyId, teams);
    }

    public async Task<TeamDetail> GetAsync(long companyId, long userId, long teamId)
    {
        var access = await _accessPolicy.RequireMemberAsync(companyId, userId);
        var team = await _accessPolicy.RequireManagesTeamAsync(access, teamId);
        return await BuildDetailAsync(team);
    }

    public async Task<List<MemberPick>> ListCandidatesAsync(long companyId, long userId, long teamId, string? search)
    {
        var access = await _accessPolicy.RequireMemberAsync(companyId, userId);
        var team = await _accessPolicy.RequireManagesTeamAsync(access, teamId);

        var ids = await _teamRepository.ListCandidatesAsync(team.TeamId, search, CANDIDATES_LIMIT);
        if (ids.Count == 0)
            return new List<MemberPick>();

        var company = await RequireCompanyAsync(companyId);
        var today = _companyClock.TodayLocal(company.TimeZone);
        var members = (await _memberRepository.ListByCompanyAsync(companyId)).ToDictionary(m => m.MemberId);
        var positions = await CurrentPositionsAsync(ids, today);
        var links = (await _teamRepository.ListCollaboratorLinksOfMembersAsync(ids))
            .GroupBy(l => l.MemberId)
            .ToDictionary(g => g.Key, g => TeamNames(g.Select(l => l.Team)));

        return ids
            .Where(members.ContainsKey)
            .Select(id => new MemberPick
            {
                MemberId = id,
                Name = members[id].User?.Name ?? string.Empty,
                Position = positions.GetValueOrDefault(id)?.Position?.Name,
                Teams = links.GetValueOrDefault(id) ?? new List<string>()
            })
            .ToList();
    }

    // ---------- Equipe (só o responsável) ----------

    public async Task<TeamInfo> CreateAsync(long companyId, long userId, TeamInsertInfo info)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        await _insertValidator.EnsureValidAsync(info);

        var name = info.Name.Trim();
        if (await _teamRepository.ExistsNameAsync(companyId, name))
            throw new ConflictException(DUPLICATE_NAME_MESSAGE);

        var now = _clock.UtcNow;
        Team team;
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            // Limite de equipes do plano (FR-007), com a assinatura travada (R-04 da 004).
            await _planLimitGuard.EnsureCanAddTeamAsync(companyId);

            team = await _teamRepository.InsertAsync(new Team
            {
                CompanyId = companyId,
                Name = name,
                CreatedByUserId = userId,
                CreatedAt = now,
                UpdatedAt = now
            });

            await _unitOfWork.CommitAsync();
        }
        catch (UniqueConstraintViolationException)
        {
            // Criação simultânea com o mesmo nome: o índice único parcial ix_teams_company_name recusou.
            await _unitOfWork.RollbackAsync();
            throw new ConflictException(DUPLICATE_NAME_MESSAGE);
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }

        _logger.LogInformation("Equipe {TeamId} criada na empresa {CompanyId} pelo usuário {UserId}.", team.TeamId, companyId, userId);
        return (await ToInfosAsync(companyId, new List<Team> { team })).Single();
    }

    public async Task<TeamInfo> RenameAsync(long companyId, long userId, long teamId, TeamUpdateInfo info)
    {
        var access = await _accessPolicy.RequireOwnerAsync(companyId, userId);
        var team = await _accessPolicy.RequireManagesTeamAsync(access, teamId);
        await _updateValidator.EnsureValidAsync(info);

        var name = info.Name.Trim();
        if (await _teamRepository.ExistsNameAsync(companyId, name, team.TeamId))
            throw new ConflictException(DUPLICATE_NAME_MESSAGE);

        // Região (014): opcional; ausente = não muda; null = tira; id de outra empresa = 400.
        if (info.HasRegionId && info.RegionId != null
            && await _regionRepository.GetByIdAsync(companyId, info.RegionId.Value) == null)
            throw new ValidationException("regionId", REGION_NOT_FOUND_MESSAGE);

        team.Name = name;
        if (info.HasRegionId)
            team.RegionId = info.RegionId;
        team.UpdatedAt = _clock.UtcNow;
        try
        {
            await _teamRepository.UpdateAsync(team);
        }
        catch (UniqueConstraintViolationException)
        {
            throw new ConflictException(DUPLICATE_NAME_MESSAGE);
        }

        _logger.LogInformation("Equipe {TeamId} renomeada na empresa {CompanyId} pelo usuário {UserId}.", team.TeamId, companyId, userId);
        return (await ToInfosAsync(companyId, new List<Team> { team })).Single();
    }

    public async Task DeleteAsync(long companyId, long userId, long teamId)
    {
        var access = await _accessPolicy.RequireOwnerAsync(companyId, userId);
        var team = await _accessPolicy.RequireManagesTeamAsync(access, teamId);

        var now = _clock.UtcNow;
        int revoked;
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            team.Delete(userId, now);
            await _teamRepository.UpdateAsync(team);
            await _teamRepository.RemoveAllLinksOfTeamAsync(team.TeamId, userId, now);
            revoked = await _invitationRepository.RevokeActiveByTeamAsync(team.TeamId, now);

            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }

        _logger.LogInformation("Equipe {TeamId} excluída na empresa {CompanyId} pelo usuário {UserId}; {Revoked} convite(s) revogado(s).",
            team.TeamId, companyId, userId, revoked);
    }

    // ---------- Colaboradores (responsável ou gerente da equipe) ----------

    public async Task<TeamDetail> AddMembersAsync(long companyId, long userId, long teamId, TeamMembersAddInfo info)
    {
        var access = await _accessPolicy.RequireMemberAsync(companyId, userId);
        var team = await _accessPolicy.RequireManagesTeamAsync(access, teamId);
        await _membersValidator.EnsureValidAsync(info);

        var ids = info.MemberIds!.Distinct().ToList();
        foreach (var id in ids)
        {
            var member = await RequireTargetAsync(companyId, id);
            if (!member.IsActive)
                throw new BusinessRuleException(INACTIVE_COLLABORATOR_MESSAGE);
        }

        var current = (await _teamRepository.ListActiveCollaboratorsAsync(new[] { team.TeamId }))
            .Select(l => l.MemberId)
            .ToHashSet();
        var now = _clock.UtcNow;
        var links = ids
            .Where(id => !current.Contains(id))
            .Select(id => new TeamMember { TeamId = team.TeamId, MemberId = id, AddedAt = now, AddedByUserId = userId })
            .ToList();

        if (links.Count > 0)
        {
            try
            {
                await _teamRepository.AddCollaboratorsAsync(links);
            }
            catch (UniqueConstraintViolationException)
            {
                // Inclusão simultânea do mesmo membro: o índice único parcial ix_team_members_active recusou.
                throw new ConflictException(ALREADY_COLLABORATOR_MESSAGE);
            }

            _logger.LogInformation("{Count} colaborador(es) incluído(s) na equipe {TeamId} da empresa {CompanyId} pelo usuário {UserId}.",
                links.Count, team.TeamId, companyId, userId);
        }

        return await BuildDetailAsync(team);
    }

    public async Task RemoveMemberAsync(long companyId, long userId, long teamId, long memberId)
    {
        var access = await _accessPolicy.RequireMemberAsync(companyId, userId);
        var team = await _accessPolicy.RequireManagesTeamAsync(access, teamId);
        await RequireTargetAsync(companyId, memberId);

        if (await _teamRepository.RemoveCollaboratorAsync(team.TeamId, memberId, userId, _clock.UtcNow))
        {
            _logger.LogInformation("Colaborador {MemberId} removido da equipe {TeamId} da empresa {CompanyId} pelo usuário {UserId}.",
                memberId, team.TeamId, companyId, userId);
        }
    }

    // ---------- Gerentes (só o responsável) ----------

    public async Task<TeamDetail> AddManagerAsync(long companyId, long userId, long teamId, TeamManagerAddInfo info)
    {
        var access = await _accessPolicy.RequireOwnerAsync(companyId, userId);
        var team = await _accessPolicy.RequireManagesTeamAsync(access, teamId);
        await _managerValidator.EnsureValidAsync(info);

        var member = await RequireTargetAsync(companyId, info.MemberId!.Value);
        if (!member.IsActive)
            throw new BusinessRuleException(INACTIVE_MANAGER_MESSAGE);
        if ((await _teamRepository.ListManagersAsync(team.TeamId)).Any(l => l.MemberId == member.MemberId))
            throw new ConflictException(ALREADY_MANAGER_MESSAGE);

        try
        {
            await _teamRepository.AddManagerAsync(new TeamManager
            {
                TeamId = team.TeamId,
                MemberId = member.MemberId,
                AssignedAt = _clock.UtcNow,
                AssignedByUserId = userId
            });
        }
        catch (UniqueConstraintViolationException)
        {
            throw new ConflictException(ALREADY_MANAGER_MESSAGE);
        }

        _logger.LogInformation("Membro {MemberId} designado gerente da equipe {TeamId} da empresa {CompanyId} pelo usuário {UserId}.",
            member.MemberId, team.TeamId, companyId, userId);
        return await BuildDetailAsync(team);
    }

    public async Task RemoveManagerAsync(long companyId, long userId, long teamId, long memberId)
    {
        var access = await _accessPolicy.RequireOwnerAsync(companyId, userId);
        var team = await _accessPolicy.RequireManagesTeamAsync(access, teamId);
        await RequireTargetAsync(companyId, memberId);

        if (await _teamRepository.RemoveManagerAsync(team.TeamId, memberId, userId, _clock.UtcNow))
        {
            _logger.LogInformation("Gerência do membro {MemberId} na equipe {TeamId} da empresa {CompanyId} removida pelo usuário {UserId}.",
                memberId, team.TeamId, companyId, userId);
        }
    }

    // ---------- Auxiliares ----------

    /// <summary>Regiões das equipes (014) em uma consulta; nenhuma consulta se nenhuma equipe tiver região.</summary>
    private async Task<Dictionary<long, RegionRef>> RegionRefsAsync(IEnumerable<Team> teams)
    {
        var ids = teams.Where(t => t.RegionId != null).Select(t => t.RegionId!.Value).Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<long, RegionRef>();
        return (await _regionRepository.ListByIdsAsync(ids))
            .ToDictionary(r => r.RegionId, r => new RegionRef { RegionId = r.RegionId, Name = r.Name });
    }

    private async Task<List<TeamInfo>> ToInfosAsync(long companyId, List<Team> teams)
    {
        if (teams.Count == 0)
            return new List<TeamInfo>();

        var teamIds = teams.Select(t => t.TeamId).ToList();
        var collaborators = (await _teamRepository.ListActiveCollaboratorsAsync(teamIds))
            .GroupBy(l => l.TeamId)
            .ToDictionary(g => g.Key, g => g.Select(l => l.MemberId).Distinct().Count());
        var managers = (await _teamRepository.ListManagersOfTeamsAsync(teamIds))
            .GroupBy(l => l.TeamId)
            .ToDictionary(g => g.Key, g => g.Select(l => l.MemberId).Distinct().ToList());
        var names = await MemberNamesAsync(companyId);
        var regions = await RegionRefsAsync(teams);

        return teams
            .OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(t => t.TeamId)
            .Select(t => new TeamInfo
            {
                TeamId = t.TeamId,
                Name = t.Name,
                Collaborators = collaborators.GetValueOrDefault(t.TeamId),
                Managers = ManagerRefs(managers.GetValueOrDefault(t.TeamId), names),
                Region = t.RegionId == null ? null : regions.GetValueOrDefault(t.RegionId.Value),
                CreatedAt = t.CreatedAt
            })
            .ToList();
    }

    private async Task<TeamDetail> BuildDetailAsync(Team team)
    {
        var company = await RequireCompanyAsync(team.CompanyId);
        var today = _companyClock.TodayLocal(company.TimeZone);

        var collaborators = (await _teamRepository.ListActiveCollaboratorsAsync(new[] { team.TeamId }))
            .GroupBy(l => l.MemberId)
            .Select(g => g.MinBy(l => l.AddedAt)!)
            .ToList();
        var managers = (await _teamRepository.ListManagersAsync(team.TeamId))
            .GroupBy(l => l.MemberId)
            .Select(g => g.MinBy(l => l.AssignedAt)!)
            .ToList();
        var managerIds = managers.Select(l => l.MemberId).ToHashSet();

        var collaboratorIds = collaborators.Select(l => l.MemberId).ToList();
        var members = (await _memberRepository.ListByCompanyAsync(team.CompanyId)).ToDictionary(m => m.MemberId);
        var positions = await CurrentPositionsAsync(collaboratorIds, today);
        var otherTeams = (await _teamRepository.ListCollaboratorLinksOfMembersAsync(collaboratorIds))
            .Where(l => l.TeamId != team.TeamId)
            .GroupBy(l => l.MemberId)
            .ToDictionary(g => g.Key, g => TeamNames(g.Select(l => l.Team)));
        var authors = await UserNamesAsync(
            collaborators.Select(l => l.AddedByUserId).Concat(managers.Select(l => l.AssignedByUserId)));

        string NameOf(long memberId) => members.GetValueOrDefault(memberId)?.User?.Name ?? string.Empty;

        var regions = await RegionRefsAsync(new[] { team });

        return new TeamDetail
        {
            TeamId = team.TeamId,
            Name = team.Name,
            Region = team.RegionId == null ? null : regions.GetValueOrDefault(team.RegionId.Value),
            Managers = managers
                .Select(l => new TeamManagerInfo
                {
                    MemberId = l.MemberId,
                    Name = NameOf(l.MemberId),
                    AssignedAt = l.AssignedAt,
                    AssignedBy = authors.GetValueOrDefault(l.AssignedByUserId) ?? string.Empty
                })
                .OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(m => m.MemberId)
                .ToList(),
            Collaborators = collaborators
                .Select(l =>
                {
                    var position = positions.GetValueOrDefault(l.MemberId);
                    return new TeamCollaboratorInfo
                    {
                        MemberId = l.MemberId,
                        Name = NameOf(l.MemberId),
                        Position = position == null
                            ? null
                            : new PositionRef { PositionId = position.PositionId, Name = position.Position?.Name ?? string.Empty },
                        IsManager = managerIds.Contains(l.MemberId),
                        OtherTeams = otherTeams.GetValueOrDefault(l.MemberId) ?? new List<string>(),
                        AddedAt = l.AddedAt,
                        AddedBy = authors.GetValueOrDefault(l.AddedByUserId) ?? string.Empty
                    };
                })
                .OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(c => c.MemberId)
                .ToList()
        };
    }

    /// <summary>Cargo vigente na data por membro (maior <c>effective_from ≤ data</c>), em lote.</summary>
    private async Task<Dictionary<long, MemberPosition>> CurrentPositionsAsync(IReadOnlyCollection<long> memberIds, DateOnly date)
    {
        if (memberIds.Count == 0)
            return new Dictionary<long, MemberPosition>();
        return (await _memberRepository.ListPositionHistoryAsync(memberIds))
            .Where(mp => mp.EffectiveFrom <= date)
            .GroupBy(mp => mp.MemberId)
            .ToDictionary(g => g.Key, g => g.MaxBy(mp => mp.EffectiveFrom)!);
    }

    private async Task<IReadOnlyDictionary<long, string>> MemberNamesAsync(long companyId) =>
        (await _memberRepository.ListByCompanyAsync(companyId)).ToDictionary(m => m.MemberId, m => m.User?.Name ?? string.Empty);

    private async Task<IReadOnlyDictionary<long, string>> UserNamesAsync(IEnumerable<long> userIds)
    {
        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<long, string>();
        return (await _userRepository.GetByIdsAsync(ids)).ToDictionary(u => u.UserId, u => u.Name);
    }

    private static List<TeamManagerRef> ManagerRefs(IEnumerable<long>? memberIds, IReadOnlyDictionary<long, string> names) =>
        (memberIds ?? Enumerable.Empty<long>())
            .Select(id => new TeamManagerRef { MemberId = id, Name = names.GetValueOrDefault(id) ?? string.Empty })
            .OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(m => m.MemberId)
            .ToList();

    internal static List<string> TeamNames(IEnumerable<Team?> teams) =>
        teams
            .Where(t => t != null)
            .DistinctBy(t => t!.TeamId)
            .Select(t => t!.Name)
            .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    private async Task<Member> RequireTargetAsync(long companyId, long memberId) =>
        await _memberRepository.GetByIdAsync(companyId, memberId)
        ?? throw new NotFoundException(MemberService.MEMBER_NOT_FOUND_MESSAGE);

    private async Task<Company> RequireCompanyAsync(long companyId) =>
        await _companyRepository.GetByIdAsync(companyId)
        ?? throw new NotFoundException(AccessContext.COMPANY_NOT_FOUND_MESSAGE);
}
