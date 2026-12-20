using Pontua.Domain.Enums;
using Pontua.Domain.Models;
using Pontua.Infra.Context;
using Pontua.Infra.Interfaces.Repository;
using Microsoft.EntityFrameworkCore;

namespace Pontua.Infra.Repository;

public class TeamRepository : ITeamRepository<Team, TeamMember, TeamManager>
{
    private readonly PontuaContext _context;

    public TeamRepository(PontuaContext context)
    {
        _context = context;
    }

    /// <summary>Vínculos ativos de colaborador em equipes não excluídas.</summary>
    private IQueryable<TeamMember> ActiveCollaborators() =>
        _context.TeamMembers.Where(tm => tm.RemovedAt == null && tm.Team!.DeletedAt == null);

    /// <summary>Gerências ativas em equipes não excluídas.</summary>
    private IQueryable<TeamManager> ActiveManagers() =>
        _context.TeamManagers.Where(tm => tm.RemovedAt == null && tm.Team!.DeletedAt == null);

    public Task<Team?> GetByIdAsync(long companyId, long teamId) =>
        _context.Teams.FirstOrDefaultAsync(t => t.CompanyId == companyId && t.TeamId == teamId && t.DeletedAt == null);

    public Task<List<Team>> ListByCompanyAsync(long companyId) =>
        _context.Teams.AsNoTracking()
            .Where(t => t.CompanyId == companyId && t.DeletedAt == null)
            .OrderBy(t => t.Name)
            .ToListAsync();

    public Task<List<Team>> ListByIdsAsync(IEnumerable<long> teamIds)
    {
        var ids = teamIds.Distinct().ToList();
        return _context.Teams.AsNoTracking()
            .Where(t => ids.Contains(t.TeamId) && t.DeletedAt == null)
            .OrderBy(t => t.Name)
            .ToListAsync();
    }

    public Task<bool> ExistsNameAsync(long companyId, string name, long? exceptTeamId = null)
    {
        var normalized = name.Trim().ToLower();
        return _context.Teams.AnyAsync(t =>
            t.CompanyId == companyId
            && t.DeletedAt == null
            && t.Name.ToLower() == normalized
            && (exceptTeamId == null || t.TeamId != exceptTeamId));
    }

    public async Task<Team> InsertAsync(Team team)
    {
        _context.Teams.Add(team);
        await _context.SaveChangesOrUniqueViolationAsync();
        return team;
    }

    public async Task<Team> UpdateAsync(Team team)
    {
        if (_context.Entry(team).State == EntityState.Detached)
            _context.Teams.Update(team);
        await _context.SaveChangesOrUniqueViolationAsync();
        return team;
    }

    public Task<List<long>> ListManagedTeamIdsAsync(long memberId) =>
        ActiveManagers().AsNoTracking()
            .Where(tm => tm.MemberId == memberId)
            .Select(tm => tm.TeamId)
            .Distinct()
            .ToListAsync();

    public Task<List<long>> ListTeamIdsAsync(long memberId) =>
        ActiveCollaborators().AsNoTracking()
            .Where(tm => tm.MemberId == memberId)
            .Select(tm => tm.TeamId)
            .Distinct()
            .ToListAsync();

    public Task<List<TeamMember>> ListActiveCollaboratorsAsync(IEnumerable<long> teamIds)
    {
        var ids = teamIds.Distinct().ToList();
        return ActiveCollaborators().AsNoTracking()
            .Where(tm => ids.Contains(tm.TeamId))
            .ToListAsync();
    }

    public Task<List<long>> ListUnassignedActiveMembersAsync(long companyId) =>
        _context.Members.AsNoTracking()
            .Where(m => m.CompanyId == companyId && m.Status == MemberStatus.Active)
            .Where(m => !_context.TeamMembers.Any(tm =>
                tm.MemberId == m.MemberId && tm.RemovedAt == null && tm.Team!.DeletedAt == null))
            .OrderBy(m => m.User!.Name)
            .Select(m => m.MemberId)
            .ToListAsync();

    public Task<bool> IsCollaboratorOfAnyAsync(long memberId, IEnumerable<long> teamIds)
    {
        var ids = teamIds.Distinct().ToList();
        if (ids.Count == 0)
            return Task.FromResult(false);
        return ActiveCollaborators().AnyAsync(tm => tm.MemberId == memberId && ids.Contains(tm.TeamId));
    }

    public Task<List<TeamManager>> ListManagersAsync(long teamId) =>
        ActiveManagers().AsNoTracking()
            .Where(tm => tm.TeamId == teamId)
            .OrderBy(tm => tm.AssignedAt)
            .ToListAsync();

    public Task<List<TeamMember>> ListCollaboratorLinksOfMembersAsync(IEnumerable<long> memberIds)
    {
        var ids = memberIds.Distinct().ToList();
        return ActiveCollaborators().AsNoTracking().Include(tm => tm.Team)
            .Where(tm => ids.Contains(tm.MemberId))
            .ToListAsync();
    }

    public Task<List<TeamMember>> ListCollaboratorHistoryOfMembersAsync(IEnumerable<long> memberIds, DateTime fromUtc, DateTime toUtc)
    {
        var ids = memberIds.Distinct().ToList();
        return _context.TeamMembers.AsNoTracking().Include(tm => tm.Team)
            .Where(tm => ids.Contains(tm.MemberId)
                && tm.Team!.DeletedAt == null
                && tm.AddedAt < toUtc
                && (tm.RemovedAt == null || tm.RemovedAt >= fromUtc))
            .ToListAsync();
    }

    public Task<List<TeamManager>> ListManagerLinksOfMembersAsync(IEnumerable<long> memberIds)
    {
        var ids = memberIds.Distinct().ToList();
        return ActiveManagers().AsNoTracking().Include(tm => tm.Team)
            .Where(tm => ids.Contains(tm.MemberId))
            .ToListAsync();
    }

    public async Task AddCollaboratorsAsync(IEnumerable<TeamMember> links)
    {
        _context.TeamMembers.AddRange(links);
        await _context.SaveChangesOrUniqueViolationAsync();
    }

    public async Task<TeamManager> AddManagerAsync(TeamManager link)
    {
        _context.TeamManagers.Add(link);
        await _context.SaveChangesOrUniqueViolationAsync();
        return link;
    }

    public async Task<List<long>> ListCandidatesAsync(long teamId, string? search, int limit = 50)
    {
        var companyId = await _context.Teams.Where(t => t.TeamId == teamId).Select(t => t.CompanyId).FirstOrDefaultAsync();
        var query = _context.Members.AsNoTracking()
            .Where(m => m.CompanyId == companyId && m.Status == MemberStatus.Active)
            .Where(m => !_context.TeamMembers.Any(tm => tm.TeamId == teamId && tm.MemberId == m.MemberId && tm.RemovedAt == null));

        var term = search?.Trim().ToLower();
        if (!string.IsNullOrEmpty(term))
            query = query.Where(m => m.User!.Name.ToLower().Contains(term));

        return await query
            .OrderBy(m => m.User!.Name)
            .Select(m => m.MemberId)
            .Take(limit)
            .ToListAsync();
    }

    public async Task RemoveAllLinksOfMemberAsync(long memberId, long userId, DateTime utcNow)
    {
        var collaborators = await _context.TeamMembers.Where(tm => tm.MemberId == memberId && tm.RemovedAt == null).ToListAsync();
        foreach (var link in collaborators)
            link.Remove(userId, utcNow);

        var managers = await _context.TeamManagers.Where(tm => tm.MemberId == memberId && tm.RemovedAt == null).ToListAsync();
        foreach (var link in managers)
            link.Remove(userId, utcNow);

        await _context.SaveChangesAsync();
    }

    public Task<List<TeamManager>> ListManagersOfTeamsAsync(IEnumerable<long> teamIds)
    {
        var ids = teamIds.Distinct().ToList();
        return ActiveManagers().AsNoTracking()
            .Where(tm => ids.Contains(tm.TeamId))
            .OrderBy(tm => tm.AssignedAt)
            .ToListAsync();
    }

    public async Task<bool> RemoveCollaboratorAsync(long teamId, long memberId, long userId, DateTime utcNow)
    {
        var links = await _context.TeamMembers
            .Where(tm => tm.TeamId == teamId && tm.MemberId == memberId && tm.RemovedAt == null)
            .ToListAsync();
        if (links.Count == 0)
            return false;
        foreach (var link in links)
            link.Remove(userId, utcNow);
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<bool> RemoveManagerAsync(long teamId, long memberId, long userId, DateTime utcNow)
    {
        var links = await _context.TeamManagers
            .Where(tm => tm.TeamId == teamId && tm.MemberId == memberId && tm.RemovedAt == null)
            .ToListAsync();
        if (links.Count == 0)
            return false;
        foreach (var link in links)
            link.Remove(userId, utcNow);
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task RemoveAllLinksOfTeamAsync(long teamId, long userId, DateTime utcNow)
    {
        var collaborators = await _context.TeamMembers.Where(tm => tm.TeamId == teamId && tm.RemovedAt == null).ToListAsync();
        foreach (var link in collaborators)
            link.Remove(userId, utcNow);

        var managers = await _context.TeamManagers.Where(tm => tm.TeamId == teamId && tm.RemovedAt == null).ToListAsync();
        foreach (var link in managers)
            link.Remove(userId, utcNow);

        await _context.SaveChangesAsync();
    }
}
