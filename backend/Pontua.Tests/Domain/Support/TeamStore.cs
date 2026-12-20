using Moq;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Tests.Domain.Support;

/// <summary>
/// <see cref="ITeamRepository{TTeam,TTeamMember,TTeamManager}"/> em memória (equipes, colaboradores e gerentes com
/// remoção lógica) para os testes que usam a <see cref="CompanyAccessPolicy"/> real.
/// </summary>
internal sealed class TeamStore
{
    private readonly Func<IEnumerable<Member>> _members;
    private long _nextId = 500;

    public TeamStore(Func<IEnumerable<Member>>? members = null)
    {
        _members = members ?? (() => Array.Empty<Member>());
        Setup();
    }

    public Mock<ITeamRepository<Team, TeamMember, TeamManager>> Mock { get; } = new();
    public ITeamRepository<Team, TeamMember, TeamManager> Object => Mock.Object;

    public List<Team> Teams { get; } = new();
    public List<TeamMember> Collaborators { get; } = new();
    public List<TeamManager> Managers { get; } = new();

    public Team AddTeam(long teamId, long companyId, string name)
    {
        var team = new Team { TeamId = teamId, CompanyId = companyId, Name = name };
        Teams.Add(team);
        return team;
    }

    public TeamMember AddCollaborator(long teamId, long memberId)
    {
        var link = new TeamMember { TeamMemberId = _nextId++, TeamId = teamId, MemberId = memberId, Team = Team(teamId) };
        Collaborators.Add(link);
        return link;
    }

    public TeamManager AddManager(long teamId, long memberId)
    {
        var link = new TeamManager { TeamManagerId = _nextId++, TeamId = teamId, MemberId = memberId, Team = Team(teamId) };
        Managers.Add(link);
        return link;
    }

    public IEnumerable<TeamMember> ActiveCollaborators =>
        Collaborators.Where(l => l.IsActive && Team(l.TeamId) is { IsDeleted: false });

    public IEnumerable<TeamManager> ActiveManagers =>
        Managers.Where(l => l.IsActive && Team(l.TeamId) is { IsDeleted: false });

    private Team? Team(long teamId) => Teams.FirstOrDefault(t => t.TeamId == teamId);

    private void Setup()
    {
        Mock.Setup(r => r.GetByIdAsync(It.IsAny<long>(), It.IsAny<long>()))
            .ReturnsAsync((long companyId, long teamId) =>
                Teams.FirstOrDefault(t => t.CompanyId == companyId && t.TeamId == teamId && !t.IsDeleted));
        Mock.Setup(r => r.ListByIdsAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((IEnumerable<long> ids) => Teams.Where(t => ids.Contains(t.TeamId) && !t.IsDeleted).OrderBy(t => t.Name).ToList());
        Mock.Setup(r => r.ListByCompanyAsync(It.IsAny<long>()))
            .ReturnsAsync((long companyId) => Teams.Where(t => t.CompanyId == companyId && !t.IsDeleted).OrderBy(t => t.Name).ToList());
        Mock.Setup(r => r.ListManagedTeamIdsAsync(It.IsAny<long>()))
            .ReturnsAsync((long memberId) => ActiveManagers.Where(l => l.MemberId == memberId).Select(l => l.TeamId).Distinct().ToList());
        Mock.Setup(r => r.ListTeamIdsAsync(It.IsAny<long>()))
            .ReturnsAsync((long memberId) => ActiveCollaborators.Where(l => l.MemberId == memberId).Select(l => l.TeamId).Distinct().ToList());
        Mock.Setup(r => r.ListActiveCollaboratorsAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((IEnumerable<long> ids) => ActiveCollaborators.Where(l => ids.Contains(l.TeamId)).ToList());
        Mock.Setup(r => r.IsCollaboratorOfAnyAsync(It.IsAny<long>(), It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((long memberId, IEnumerable<long> ids) => ActiveCollaborators.Any(l => l.MemberId == memberId && ids.Contains(l.TeamId)));
        Mock.Setup(r => r.ListManagersAsync(It.IsAny<long>()))
            .ReturnsAsync((long teamId) => ActiveManagers.Where(l => l.TeamId == teamId).ToList());
        Mock.Setup(r => r.ListCollaboratorLinksOfMembersAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((IEnumerable<long> ids) => ActiveCollaborators.Where(l => ids.Contains(l.MemberId)).ToList());
        Mock.Setup(r => r.ListCollaboratorHistoryOfMembersAsync(It.IsAny<IEnumerable<long>>(), It.IsAny<DateTime>(), It.IsAny<DateTime>()))
            .ReturnsAsync((IEnumerable<long> ids, DateTime fromUtc, DateTime toUtc) => Collaborators
                .Where(l => ids.Contains(l.MemberId) && Team(l.TeamId) is { IsDeleted: false }
                    && l.AddedAt < toUtc && (l.RemovedAt == null || l.RemovedAt >= fromUtc))
                .Select(l => { l.Team = Team(l.TeamId); return l; })
                .ToList());
        Mock.Setup(r => r.ListManagerLinksOfMembersAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((IEnumerable<long> ids) => ActiveManagers.Where(l => ids.Contains(l.MemberId)).ToList());
        Mock.Setup(r => r.ListUnassignedActiveMembersAsync(It.IsAny<long>()))
            .ReturnsAsync((long companyId) => _members()
                .Where(m => m.CompanyId == companyId && m.IsActive && ActiveCollaborators.All(l => l.MemberId != m.MemberId))
                .Select(m => m.MemberId)
                .ToList());
        Mock.Setup(r => r.RemoveAllLinksOfMemberAsync(It.IsAny<long>(), It.IsAny<long>(), It.IsAny<DateTime>()))
            .Returns((long memberId, long userId, DateTime now) =>
            {
                foreach (var link in Collaborators.Where(l => l.MemberId == memberId))
                    link.Remove(userId, now);
                foreach (var link in Managers.Where(l => l.MemberId == memberId))
                    link.Remove(userId, now);
                return Task.CompletedTask;
            });

        // ---------- Escrita e consultas da gestão de equipes ----------

        Mock.Setup(r => r.ExistsNameAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<long?>()))
            .ReturnsAsync((long companyId, string name, long? except) => Teams.Any(t =>
                t.CompanyId == companyId && !t.IsDeleted && t.TeamId != except
                && string.Equals(t.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)));
        Mock.Setup(r => r.InsertAsync(It.IsAny<Team>()))
            .ReturnsAsync((Team team) =>
            {
                team.TeamId = _nextId++;
                Teams.Add(team);
                return team;
            });
        Mock.Setup(r => r.UpdateAsync(It.IsAny<Team>())).ReturnsAsync((Team team) => team);
        Mock.Setup(r => r.AddCollaboratorsAsync(It.IsAny<IEnumerable<TeamMember>>()))
            .Returns((IEnumerable<TeamMember> links) =>
            {
                foreach (var link in links)
                {
                    link.TeamMemberId = _nextId++;
                    link.Team = Team(link.TeamId);
                    Collaborators.Add(link);
                }
                return Task.CompletedTask;
            });
        Mock.Setup(r => r.AddManagerAsync(It.IsAny<TeamManager>()))
            .ReturnsAsync((TeamManager link) =>
            {
                link.TeamManagerId = _nextId++;
                link.Team = Team(link.TeamId);
                Managers.Add(link);
                return link;
            });
        Mock.Setup(r => r.ListManagersOfTeamsAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((IEnumerable<long> ids) => ActiveManagers.Where(l => ids.Contains(l.TeamId)).ToList());
        Mock.Setup(r => r.ListCandidatesAsync(It.IsAny<long>(), It.IsAny<string?>(), It.IsAny<int>()))
            .ReturnsAsync((long teamId, string? search, int limit) =>
            {
                var companyId = Team(teamId)?.CompanyId;
                return _members()
                    .Where(m => m.CompanyId == companyId && m.IsActive)
                    .Where(m => !ActiveCollaborators.Any(l => l.TeamId == teamId && l.MemberId == m.MemberId))
                    .Where(m => string.IsNullOrWhiteSpace(search)
                                || (m.User?.Name ?? string.Empty).Contains(search.Trim(), StringComparison.OrdinalIgnoreCase))
                    .OrderBy(m => m.User?.Name)
                    .Select(m => m.MemberId)
                    .Take(limit)
                    .ToList();
            });
        Mock.Setup(r => r.RemoveCollaboratorAsync(It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<DateTime>()))
            .ReturnsAsync((long teamId, long memberId, long userId, DateTime now) =>
            {
                var links = Collaborators.Where(l => l.TeamId == teamId && l.MemberId == memberId && l.IsActive).ToList();
                links.ForEach(l => l.Remove(userId, now));
                return links.Count > 0;
            });
        Mock.Setup(r => r.RemoveManagerAsync(It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<DateTime>()))
            .ReturnsAsync((long teamId, long memberId, long userId, DateTime now) =>
            {
                var links = Managers.Where(l => l.TeamId == teamId && l.MemberId == memberId && l.IsActive).ToList();
                links.ForEach(l => l.Remove(userId, now));
                return links.Count > 0;
            });
        Mock.Setup(r => r.RemoveAllLinksOfTeamAsync(It.IsAny<long>(), It.IsAny<long>(), It.IsAny<DateTime>()))
            .Returns((long teamId, long userId, DateTime now) =>
            {
                foreach (var link in Collaborators.Where(l => l.TeamId == teamId))
                    link.Remove(userId, now);
                foreach (var link in Managers.Where(l => l.TeamId == teamId))
                    link.Remove(userId, now);
                return Task.CompletedTask;
            });
    }
}

/// <summary>Montagem da <see cref="CompanyAccessPolicy"/> real nos testes.</summary>
internal static class TestAccessPolicy
{
    /// <summary>
    /// Configura <c>PositionRecordsPunchesOnAsync</c> sobre as versões em memória (sem versão vigente → <c>true</c>).
    /// </summary>
    public static void SetupRecordsPunches(Mock<IScheduleRepository<Schedule>> schedules, Func<IEnumerable<Schedule>> store) =>
        schedules.Setup(r => r.PositionRecordsPunchesOnAsync(It.IsAny<long>(), It.IsAny<DateOnly>()))
            .ReturnsAsync((long positionId, DateOnly date) => store()
                .Where(s => s.PositionId == positionId && s.EffectiveFrom <= date)
                .MaxBy(s => s.EffectiveFrom)?.RecordsPunches ?? true);

    public static CompanyAccessPolicy Create(
        ICompanyRepository<Company> companies,
        IMemberRepository<Member, MemberPosition> members,
        TeamStore teams,
        Mock<IScheduleRepository<Schedule>> schedules,
        ICompanyClock companyClock,
        Func<IEnumerable<Schedule>>? scheduleStore = null)
    {
        SetupRecordsPunches(schedules, scheduleStore ?? (() => Array.Empty<Schedule>()));
        return new CompanyAccessPolicy(companies, members, teams.Object, schedules.Object, companyClock);
    }
}
