using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.DTO.Teams;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>
/// Visão de equipes (R-08 da 003), montada em lote: colaboradores ativos (1 consulta), versões de cargo e jornada,
/// marcações de hoje (1 consulta) e pendências de qualquer data (1 consulta agregada por membro); a avaliação do dia
/// usa o mesmo <see cref="IScheduleResolver"/> + <see cref="DayEvaluator"/> do painel e do resumo de horas.
/// Nas listas de colaboradores, <c>pendingDays</c> (011, R-07) avalia em lote a janela de pendências
/// (<see cref="DayIssueClassifier.Window"/>) com a mesma regra do histórico e do painel.
/// </summary>
public class TeamOverviewService : ITeamOverviewService
{
    public const string FORBIDDEN_MESSAGE = "Somente o responsável ou um gerente de equipe pode ver a visão de equipes.";

    private readonly ITeamRepository<Team, TeamMember, TeamManager> _teamRepository;
    private readonly IMemberRepository<Member, MemberPosition> _memberRepository;
    private readonly IScheduleRepository<Schedule> _scheduleRepository;
    private readonly IPunchRepository<Punch, PunchStatusChange> _punchRepository;
    private readonly ICompanyRepository<Company> _companyRepository;
    private readonly ICompanyAccessPolicy _accessPolicy;
    private readonly IScheduleResolver _scheduleResolver;
    private readonly ICompanyClock _companyClock;
    private readonly IDayJustificationRepository<DayJustification> _justificationRepository;

    private readonly IHolidayCalendarLoader _holidayLoader;

    public TeamOverviewService(
        ITeamRepository<Team, TeamMember, TeamManager> teamRepository,
        IMemberRepository<Member, MemberPosition> memberRepository,
        IScheduleRepository<Schedule> scheduleRepository,
        IPunchRepository<Punch, PunchStatusChange> punchRepository,
        ICompanyRepository<Company> companyRepository,
        ICompanyAccessPolicy accessPolicy,
        IScheduleResolver scheduleResolver,
        ICompanyClock companyClock,
        IDayJustificationRepository<DayJustification> justificationRepository,
        IHolidayCalendarLoader holidayLoader)
    {
        _holidayLoader = holidayLoader;
        _teamRepository = teamRepository;
        _memberRepository = memberRepository;
        _scheduleRepository = scheduleRepository;
        _punchRepository = punchRepository;
        _companyRepository = companyRepository;
        _accessPolicy = accessPolicy;
        _scheduleResolver = scheduleResolver;
        _companyClock = companyClock;
        _justificationRepository = justificationRepository;
    }

    public async Task<List<TeamOverview>> GetOverviewAsync(long companyId, long userId)
    {
        var access = await _accessPolicy.RequireMemberAsync(companyId, userId);
        if (!access.CanSuperviseAnyone)
            throw new ForbiddenException(FORBIDDEN_MESSAGE);

        var teams = access.IsOwner
            ? await _teamRepository.ListByCompanyAsync(companyId)
            : await _teamRepository.ListByIdsAsync(access.ManagedTeamIds);
        var teamIds = teams.Select(t => t.TeamId).ToList();

        var collaborators = teamIds.Count == 0
            ? new Dictionary<long, HashSet<long>>()
            : (await _teamRepository.ListActiveCollaboratorsAsync(teamIds))
                .GroupBy(l => l.TeamId)
                .ToDictionary(g => g.Key, g => g.Select(l => l.MemberId).ToHashSet());
        var unassigned = access.IsOwner
            ? await _teamRepository.ListUnassignedActiveMembersAsync(companyId)
            : new List<long>();
        var managers = teamIds.Count == 0
            ? new Dictionary<long, List<long>>()
            : (await _teamRepository.ListManagersOfTeamsAsync(teamIds))
                .GroupBy(l => l.TeamId)
                .ToDictionary(g => g.Key, g => g.Select(l => l.MemberId).Distinct().ToList());

        var memberIds = collaborators.Values.SelectMany(ids => ids).Concat(unassigned).Distinct().ToList();
        var today = await EvaluateTodayAsync(companyId, memberIds);
        var names = today.Members.ToDictionary(m => m.Key, m => m.Value.User?.Name ?? string.Empty);
        // Nomes dos gerentes que não são colaboradores de nenhuma equipe visível.
        var missingNames = managers.Values.SelectMany(ids => ids).Where(id => !names.ContainsKey(id)).ToHashSet();
        if (missingNames.Count > 0)
        {
            foreach (var member in (await _memberRepository.ListByCompanyAsync(companyId)).Where(m => missingNames.Contains(m.MemberId)))
                names[member.MemberId] = member.User?.Name ?? string.Empty;
        }

        var result = teams
            .OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(t => t.TeamId)
            .Select(t => Summarize(
                t.TeamId,
                t.Name,
                collaborators.GetValueOrDefault(t.TeamId) ?? new HashSet<long>(),
                today,
                (managers.GetValueOrDefault(t.TeamId) ?? new List<long>())
                    .Select(id => new TeamManagerRef { MemberId = id, Name = names.GetValueOrDefault(id) ?? string.Empty })
                    .OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(m => m.MemberId)
                    .ToList()))
            .ToList();

        // Grupo "Sem equipe": só para o responsável e só se houver alguém (FR-021).
        var unassignedActive = unassigned.Where(today.Members.ContainsKey).ToHashSet();
        if (access.IsOwner && unassignedActive.Count > 0)
            result.Add(Summarize(null, TeamOverview.UNASSIGNED_NAME, unassignedActive, today, new List<TeamManagerRef>()));

        return result;
    }

    public async Task<List<CollaboratorStatus>> GetCollaboratorsAsync(long companyId, long userId, long teamId)
    {
        var access = await _accessPolicy.RequireMemberAsync(companyId, userId);
        var team = await _accessPolicy.RequireManagesTeamAsync(access, teamId);

        var memberIds = (await _teamRepository.ListActiveCollaboratorsAsync(new[] { team.TeamId }))
            .Select(l => l.MemberId)
            .Distinct()
            .ToList();
        var managerIds = (await _teamRepository.ListManagersAsync(team.TeamId)).Select(l => l.MemberId).ToHashSet();

        var today = await EvaluateTodayAsync(companyId, memberIds, withPendingDays: true);
        return ToStatuses(today, memberIds, managerIds);
    }

    public async Task<List<CollaboratorStatus>> GetUnassignedAsync(long companyId, long userId)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);

        var memberIds = await _teamRepository.ListUnassignedActiveMembersAsync(companyId);
        var today = await EvaluateTodayAsync(companyId, memberIds, withPendingDays: true);
        return ToStatuses(today, memberIds, new HashSet<long>());
    }

    // ---------- Avaliação em lote ----------

    /// <summary>
    /// Situação de hoje de cada colaborador (R-08): <c>noPunch</c> se o cargo não registra ponto; <c>dayOff</c> se
    /// não é dia útil; <c>missing</c> se dia útil sem marcações efetivas; <c>complete</c> se todos os períodos
    /// previstos do dia estão cobertos por marcações efetivas (válidas, aprovadas ou pendentes); senão
    /// <c>working</c>. Diferente de <see cref="DayEvaluation.Incomplete"/> (só válidas e aprovadas), as pendentes
    /// contam aqui. Dia útil sem marcações mas com justificativa aprovada (012) é <c>dayOff</c>; feriado (014) não é
    /// dia útil, logo <c>dayOff</c>.
    /// </summary>
    public static string SituationOf(DayEvaluation day)
    {
        if (!day.RecordsPunches)
            return DaySituations.NO_PUNCH;
        if (!day.IsWorkDay)
            return DaySituations.DAY_OFF;
        if (EffectivePunches(day) == 0)
            // Falta abonada por justificativa aprovada de dia inteiro (012): não é "sem marcação"; conta como folga do
            // dia. A parcial (013) não abona a falta: continua "sem marcação".
            return day.IsJustified && !day.Justification!.IsPartial ? DaySituations.DAY_OFF : DaySituations.MISSING;
        return AllPeriodsCovered(day) ? DaySituations.COMPLETE : DaySituations.WORKING;
    }

    /// <summary>
    /// Com horários previstos em todos os períodos: cada período tem uma marcação efetiva associada pelo
    /// <see cref="DayEvaluator"/> (as que contam ocupam o período; inclusões pendentes recebem o período hipotético;
    /// correções pendentes herdam o da original). Sem horários previstos: nº de marcações efetivas ≥ nº de períodos.
    /// Jornada sem períodos: nº par de marcações efetivas.
    /// </summary>
    private static bool AllPeriodsCovered(DayEvaluation day)
    {
        var periods = day.Schedule?.Periods ?? Array.Empty<ResolvedPeriod>();
        var effective = day.Punches.Where(p => p.Punch.IsEffective).ToList();
        if (periods.Count == 0)
            return effective.Count % 2 == 0;
        if (periods.All(p => p.ExpectedTime != null))
        {
            var covered = effective.Where(p => p.Period != null).Select(p => p.Period!.Sequence).ToHashSet();
            return periods.All(p => covered.Contains(p.Sequence));
        }
        return effective.Count >= periods.Count;
    }

    private static int EffectivePunches(DayEvaluation day) => day.Punches.Count(p => p.Punch.IsEffective);

    private sealed record TodayData(
        IReadOnlyDictionary<long, Member> Members,
        IReadOnlyDictionary<long, DayEvaluation> Days,
        IReadOnlyDictionary<long, string?> Positions,
        IReadOnlyDictionary<long, int> Pending,
        IReadOnlyDictionary<long, int> PendingDays);

    /// <summary>
    /// Avalia hoje para os membros ativos. Com <paramref name="withPendingDays"/>, conta também os dias com pendência
    /// (<see cref="DayIssueClassifier.Classify"/> diferente de <c>null</c>) na janela
    /// <see cref="DayIssueClassifier.Window"/>, só nos dias em que o membro estava ativo — a mesma contagem que o
    /// histórico devolve com <c>filter=issues</c> nessa janela. Uma única consulta de marcações cobre janela e hoje.
    /// </summary>
    private async Task<TodayData> EvaluateTodayAsync(long companyId, IReadOnlyCollection<long> memberIds, bool withPendingDays = false)
    {
        if (memberIds.Count == 0)
        {
            return new TodayData(
                new Dictionary<long, Member>(), new Dictionary<long, DayEvaluation>(),
                new Dictionary<long, string?>(), new Dictionary<long, int>(), new Dictionary<long, int>());
        }

        var company = await _companyRepository.GetByIdAsync(companyId)
            ?? throw new NotFoundException(AccessContext.COMPANY_NOT_FOUND_MESSAGE);
        var today = _companyClock.TodayLocal(company.TimeZone);

        // Só membros ativos (vínculos de inativos já são encerrados na desativação, FR-010).
        var wanted = memberIds.ToHashSet();
        var members = (await _memberRepository.ListByCompanyAsync(companyId))
            .Where(m => wanted.Contains(m.MemberId) && m.IsActive)
            .ToDictionary(m => m.MemberId);
        var ids = members.Keys.ToList();
        if (ids.Count == 0)
        {
            return new TodayData(
                members, new Dictionary<long, DayEvaluation>(), new Dictionary<long, string?>(),
                new Dictionary<long, int>(), new Dictionary<long, int>());
        }

        var window = DayIssueClassifier.Window(today);
        var start = withPendingDays ? window.Start : today;
        // Feriados (014) no mesmo lote: feriado é dia não útil → dayOff hoje e sem pendência na janela.
        var versions = await ScheduleVersions.LoadAsync(
            _memberRepository, _scheduleRepository, ids, HolidayWindow.For(_holidayLoader, company, start, today));
        var schedules = _scheduleResolver.ResolveRange(
            ids, start, today, versions.MemberPositions, versions.Schedules, versions.Holidays);
        var punches = (await _punchRepository.ListByCompanyAsync(companyId, start, today, ids))
            .GroupBy(p => (p.MemberId, p.WorkDate))
            .ToDictionary(g => g.Key, g => g.ToList());
        var pending = await _punchRepository.CountPendingByMembersAsync(companyId, ids);
        // Justificativas ativas do intervalo, em lote (012, R-02).
        var justifications = (await _justificationRepository.ListActiveAsync(companyId, start, today, ids))
            .ToDictionary(j => (j.MemberId, j.WorkDate));

        var positions = versions.MemberPositions
            .Where(mp => mp.EffectiveFrom <= today)
            .GroupBy(mp => mp.MemberId)
            .ToDictionary(g => g.Key, g => g.MaxBy(mp => mp.EffectiveFrom)!.Position?.Name);

        var days = ids.ToDictionary(
            id => id,
            id => DayEvaluator.Evaluate(
                today,
                schedules[id].GetValueOrDefault(today),
                punches.TryGetValue((id, today), out var memberPunches) ? memberPunches : new List<Punch>(),
                countsExpected: MemberActivity.IsActiveOn(members[id], today, company.TimeZone, _companyClock),
                justification: justifications.GetValueOrDefault((id, today))));

        // Janela de pendências (011, R-04/R-07): só dias em que o membro estava ativo; todos são passados.
        var pendingDays = new Dictionary<long, int>();
        if (withPendingDays)
        {
            foreach (var id in ids)
            {
                pendingDays[id] = window.Days()
                    .Where(day => MemberActivity.IsActiveOn(members[id], day, company.TimeZone, _companyClock))
                    .Count(day => DayIssueClassifier.Classify(
                        DayEvaluator.Evaluate(
                            day,
                            schedules[id].GetValueOrDefault(day),
                            punches.TryGetValue((id, day), out var dayPunches) ? dayPunches : new List<Punch>(),
                            countsExpected: true,
                            justification: justifications.GetValueOrDefault((id, day))),
                        today) != null);
            }
        }

        return new TodayData(members, days, positions, pending, pendingDays);
    }

    private static TeamOverview Summarize(
        long? teamId,
        string name,
        IReadOnlyCollection<long> memberIds,
        TodayData today,
        List<TeamManagerRef> managers)
    {
        var active = memberIds.Where(today.Days.ContainsKey).ToList();
        return new TeamOverview
        {
            TeamId = teamId,
            Name = name,
            Collaborators = active.Count,
            MissingToday = active.Count(id => SituationOf(today.Days[id]) == DaySituations.MISSING),
            PendingPunches = active.Sum(id => today.Pending.GetValueOrDefault(id)),
            Managers = managers
        };
    }

    private static List<CollaboratorStatus> ToStatuses(TodayData today, IEnumerable<long> memberIds, IReadOnlySet<long> managerIds) =>
        memberIds
            .Distinct()
            .Where(today.Days.ContainsKey)
            .Select(id =>
            {
                var day = today.Days[id];
                return new CollaboratorStatus
                {
                    MemberId = id,
                    Name = today.Members[id].User?.Name ?? string.Empty,
                    Position = today.Positions.GetValueOrDefault(id),
                    RecordsPunches = day.RecordsPunches,
                    DaySituation = SituationOf(day),
                    PendingPunches = today.Pending.GetValueOrDefault(id),
                    PendingDays = today.PendingDays.GetValueOrDefault(id),
                    IsManager = managerIds.Contains(id),
                    PunchesToday = EffectivePunches(day)
                };
            })
            .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(s => s.MemberId)
            .ToList();
}
