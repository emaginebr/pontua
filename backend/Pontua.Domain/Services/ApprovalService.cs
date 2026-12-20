using FluentValidation;
using Microsoft.Extensions.Logging;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Validators;
using Pontua.DTO.Approvals;
using Pontua.DTO.Punches;
using Pontua.DTO.Teams;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>
/// Painel de pendências (R-12) e aprovação/rejeição de marcações (R-11, FR-024, FR-025). O painel é montado em
/// memória a partir de consultas em lote (membros, versões de cargo/jornada e marcações do intervalo); as mudanças
/// de status usam o <c>UpdateStatusAsync</c> condicionado ao status anterior, numa transação.
/// </summary>
public class ApprovalService : IApprovalService
{
    public const string PANEL_FORBIDDEN_MESSAGE = "Somente o responsável ou um gerente de equipe pode ver o painel de pendências.";
    public const string OWN_PUNCH_MESSAGE =
        "Gerentes não podem analisar as próprias marcações. Elas são analisadas pelo responsável ou por outro gerente da equipe.";
    /// <summary>A marcação já não está pendente (decidida por outra pessoa, inclusive em decisão simultânea) → 409.</summary>
    public const string NOT_PENDING_MESSAGE = "Esta marcação já foi decidida.";
    public const string ORIGINAL_UNAVAILABLE_MESSAGE = "A marcação original já não está válida ou aprovada.";

    /// <summary>Nota gravada na original substituída por uma correção aprovada.</summary>
    public const string SUPERSEDED_NOTE = "auto: substituída pela correção NSR {0}";

    private readonly IPunchRepository<Punch, PunchStatusChange> _punchRepository;
    private readonly IMemberRepository<Member, MemberPosition> _memberRepository;
    private readonly IScheduleRepository<Schedule> _scheduleRepository;
    private readonly ITeamRepository<Team, TeamMember, TeamManager> _teamRepository;
    private readonly ICompanyRepository<Company> _companyRepository;
    private readonly IUserRepository<User> _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICompanyAccessPolicy _accessPolicy;
    private readonly IScheduleResolver _scheduleResolver;
    private readonly ICompanyClock _companyClock;
    private readonly IClock _clock;
    private readonly IValidator<ReviewInsertInfo> _reviewValidator;
    private readonly ILogger<ApprovalService> _logger;
    private readonly IDayJustificationRepository<DayJustification> _justificationRepository;
    private readonly IHolidayCalendarLoader _holidayLoader;

    public ApprovalService(
        IPunchRepository<Punch, PunchStatusChange> punchRepository,
        IMemberRepository<Member, MemberPosition> memberRepository,
        IScheduleRepository<Schedule> scheduleRepository,
        ITeamRepository<Team, TeamMember, TeamManager> teamRepository,
        ICompanyRepository<Company> companyRepository,
        IUserRepository<User> userRepository,
        IUnitOfWork unitOfWork,
        ICompanyAccessPolicy accessPolicy,
        IScheduleResolver scheduleResolver,
        ICompanyClock companyClock,
        IClock clock,
        IValidator<ReviewInsertInfo> reviewValidator,
        ILogger<ApprovalService> logger,
        IDayJustificationRepository<DayJustification> justificationRepository,
        IHolidayCalendarLoader holidayLoader)
    {
        _holidayLoader = holidayLoader;
        _punchRepository = punchRepository;
        _memberRepository = memberRepository;
        _scheduleRepository = scheduleRepository;
        _teamRepository = teamRepository;
        _companyRepository = companyRepository;
        _userRepository = userRepository;
        _unitOfWork = unitOfWork;
        _accessPolicy = accessPolicy;
        _scheduleResolver = scheduleResolver;
        _companyClock = companyClock;
        _clock = clock;
        _reviewValidator = reviewValidator;
        _logger = logger;
        _justificationRepository = justificationRepository;
    }

    public async Task<List<PendingPanelDay>> GetPanelAsync(long companyId, long userId, PanelQuery? query)
    {
        var access = await _accessPolicy.RequireMemberAsync(companyId, userId);
        if (!access.CanSuperviseAnyone)
            throw new ForbiddenException(PANEL_FORBIDDEN_MESSAGE);
        var type = ParseType(query?.Type);

        var company = await RequireCompanyAsync(companyId);
        var timeZone = company.TimeZone;
        var today = _companyClock.TodayLocal(timeZone);
        var range = DateRangeResolver.Resolve(query, today);

        // 1) Membros (com usuário) que estiveram ativos em algum dia do intervalo, no escopo do chamador: o gerente vê
        //    os colaboradores atuais das equipes que gerencia (R-06 da 003) e não se vê no painel — as próprias
        //    marcações são analisadas pelo responsável ou por outro gerente.
        var supervised = await _accessPolicy.SupervisedMemberIdsAsync(access);

        // Filtro por equipe: colaboradores atuais (responsável: qualquer equipe; gerente: só as que gerencia → 403).
        HashSet<long>? teamMembers = null;
        if (query?.TeamId != null)
        {
            var team = await _accessPolicy.RequireManagesTeamAsync(access, query.TeamId.Value);
            teamMembers = (await _teamRepository.ListActiveCollaboratorsAsync(new[] { team.TeamId }))
                .Select(l => l.MemberId)
                .ToHashSet();
        }

        var companyMembers = await _memberRepository.ListByCompanyAsync(companyId);
        var members = companyMembers
            .Where(m => m.ActiveSince <= range.End
                        && (m.DeactivatedAt == null || _companyClock.LocalDate(m.DeactivatedAt.Value, timeZone) > range.Start))
            .Where(m => supervised == null || supervised.Contains(m.MemberId))
            .Where(m => teamMembers == null || teamMembers.Contains(m.MemberId))
            .Where(m => access.IsOwner || m.MemberId != access.MemberId)
            .OrderBy(m => m.User?.Name ?? string.Empty, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(m => m.MemberId)
            .ToList();
        if (members.Count == 0)
            return new List<PendingPanelDay>();
        var memberIds = members.Select(m => m.MemberId).ToList();

        // 2) Versões de cargo e jornada e feriados (014), em lote.
        var versions = await ScheduleVersions.LoadAsync(
            _memberRepository, _scheduleRepository, memberIds, HolidayWindow.For(_holidayLoader, company, range));
        var schedules = _scheduleResolver.ResolveRange(
            memberIds, range.Start, range.End, versions.MemberPositions, versions.Schedules, versions.Holidays);
        var positionHistory = versions.MemberPositions
            .GroupBy(mp => mp.MemberId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(mp => mp.EffectiveFrom).ToList());

        // 3) Marcações do intervalo (índice (company_id, work_date)).
        var punchesByMemberDay = (await _punchRepository.ListByCompanyAsync(companyId, range.Start, range.End, memberIds))
            .GroupBy(p => (p.MemberId, p.WorkDate))
            .ToDictionary(g => g.Key, g => g.ToList());

        // 4) Justificativas ativas do intervalo (012, R-02): pedido aguardando vira situação pending.
        var justifications = (await _justificationRepository.ListActiveAsync(companyId, range.Start, range.End, memberIds))
            .ToDictionary(j => (j.MemberId, j.WorkDate));

        var entries = new List<(DateOnly Date, Member Member, string? Position, string Situation, DayEvaluation Day)>();
        for (var day = range.End; day >= range.Start; day = day.AddDays(-1))
        {
            foreach (var member in members)
            {
                if (!MemberActivity.IsActiveOn(member, day, timeZone, _companyClock))
                    continue;

                // Cargo vigente no dia: filtro por cargo. Cargo sem ponto nunca gera missing (DayEvaluator, R-02).
                var position = positionHistory.TryGetValue(member.MemberId, out var history)
                    ? history.FirstOrDefault(mp => mp.EffectiveFrom <= day)
                    : null;
                if (query?.PositionId != null && position?.PositionId != query.PositionId)
                    continue;

                var evaluation = DayEvaluator.Evaluate(
                    day,
                    schedules[member.MemberId].GetValueOrDefault(day),
                    punchesByMemberDay.TryGetValue((member.MemberId, day), out var dayPunches) ? dayPunches : new List<Punch>(),
                    countsExpected: day <= today,
                    justification: justifications.GetValueOrDefault((member.MemberId, day)));

                // Regra única (011, R-02/R-03): pending > incomplete > missing; hoje só como pending.
                var situation = DayIssueClassifier.Classify(evaluation, today);
                if (situation == null || (type != PanelQuery.TYPE_ALL && type != situation))
                    continue;

                entries.Add((day, member, position?.Position?.Name, situation, evaluation));
            }
        }

        var reviews = await ReviewsAsync(entries.SelectMany(e => e.Day.Punches.Select(p => p.Punch)));
        var teams = await CurrentTeamsAsync(entries.Select(e => e.Member.MemberId));
        var memberNames = companyMembers.ToDictionary(m => m.MemberId, m => m.User?.Name ?? string.Empty);
        return entries
            .GroupBy(e => e.Date)
            .Select(g => new PendingPanelDay
            {
                Date = g.Key,
                Members = g.Select(e => new PendingPanelMember
                {
                    MemberId = e.Member.MemberId,
                    Name = e.Member.User?.Name ?? string.Empty,
                    Position = e.Position,
                    Teams = teams.GetValueOrDefault(e.Member.MemberId) ?? new List<TeamRef>(),
                    Situation = e.Situation,
                    IsWorkDay = e.Day.IsWorkDay,
                    Punches = e.Day.Punches
                        .Select(p => PunchMapper.ToInfo(p.Punch, p.Period?.Name, timeZone, _companyClock,
                            reviews.TryGetValue(p.Punch.PunchId, out var review) ? review : null))
                        .ToList(),
                    Justification = e.Day.Justification is { Status: JustificationStatus.Pending } pending
                        ? JustificationMapper.ToInfo(pending, memberNames)
                        : null
                }).ToList()
            })
            .ToList();
    }

    public Task<PunchInfo> ApproveAsync(long companyId, long userId, long punchId, ReviewInsertInfo? info) =>
        ReviewAsync(companyId, userId, punchId, info, PunchStatus.Approved);

    public Task<PunchInfo> RejectAsync(long companyId, long userId, long punchId, ReviewInsertInfo? info) =>
        ReviewAsync(companyId, userId, punchId, info, PunchStatus.Rejected);

    private async Task<PunchInfo> ReviewAsync(long companyId, long userId, long punchId, ReviewInsertInfo? info, PunchStatus decision)
    {
        var access = await _accessPolicy.RequireMemberAsync(companyId, userId);
        info ??= new ReviewInsertInfo();
        await _reviewValidator.EnsureValidAsync(info);

        var company = await RequireCompanyAsync(companyId);
        var punch = await _punchRepository.GetByIdAsync(companyId, punchId)
            ?? throw new NotFoundException(PunchService.PUNCH_NOT_FOUND_MESSAGE);

        // Gerente não analisa a própria marcação; o responsável analisa qualquer uma, inclusive as suas.
        await _accessPolicy.RequireCanReviewAsync(access, punch.MemberId, OWN_PUNCH_MESSAGE);
        if (punch.Status != PunchStatus.Pending)
            throw new ConflictException(NOT_PENDING_MESSAGE);

        var now = _clock.UtcNow;
        PunchStatusChange change;
        Punch? original = null;
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            change = punch.ChangeStatus(decision, userId, info.Note, now);
            if (!await _punchRepository.UpdateStatusAsync(punch, change))
                throw new ConflictException(NOT_PENDING_MESSAGE);

            // Correção aprovada (R-11): a original deixa de contar e vira Superseded, mantida consultável.
            if (decision == PunchStatus.Approved && punch.ReplacesPunchId != null)
            {
                original = await _punchRepository.GetByIdAsync(companyId, punch.ReplacesPunchId.Value)
                    ?? throw new ConflictException(ORIGINAL_UNAVAILABLE_MESSAGE);
                var originalChange = original.ChangeStatus(
                    PunchStatus.Superseded, userId, string.Format(SUPERSEDED_NOTE, punch.Nsr), now);
                if (!await _punchRepository.UpdateStatusAsync(original, originalChange))
                    throw new ConflictException(ORIGINAL_UNAVAILABLE_MESSAGE);
            }

            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }

        _logger.LogInformation(
            "Marcação {PunchId} (NSR {Nsr}) do membro {MemberId} na empresa {CompanyId} analisada pelo usuário {UserId}: {Status}; original substituída: {SupersededPunchId}.",
            punch.PunchId, punch.Nsr, punch.MemberId, companyId, userId, punch.Status, original?.PunchId);

        var reviewer = await _userRepository.GetByIdAsync(userId);
        var periodNames = await MemberDays.PeriodNamesAsync(
            _memberRepository, _scheduleRepository, _punchRepository, _scheduleResolver, _holidayLoader, company, punch.MemberId, new[] { punch });
        return PunchMapper.ToInfo(
            punch,
            periodNames.GetValueOrDefault(punch.PunchId),
            company.TimeZone,
            _companyClock,
            new ReviewInfo { By = reviewer?.Name ?? string.Empty, At = change.ChangedAt, Note = change.Note });
    }

    /// <summary>
    /// Equipes atuais de que cada membro é colaborador (vínculo ativo, equipe não excluída), por nome — todas, e não
    /// só as gerenciadas pelo chamador (A-10 da revisão T065). Uma consulta em lote, só se houver membros.
    /// </summary>
    private async Task<IReadOnlyDictionary<long, List<TeamRef>>> CurrentTeamsAsync(IEnumerable<long> memberIds)
    {
        var ids = memberIds.Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<long, List<TeamRef>>();

        return (await _teamRepository.ListCollaboratorLinksOfMembersAsync(ids))
            .GroupBy(l => l.MemberId)
            .ToDictionary(g => g.Key, g => MemberService.ToTeamRefs(g.Select(l => l.Team)));
    }

    /// <summary>Última análise das marcações aprovadas/rejeitadas informadas (uma consulta em lote, só se houver).</summary>
    private async Task<IReadOnlyDictionary<long, ReviewInfo>> ReviewsAsync(IEnumerable<Punch> punches)
    {
        var reviewed = punches.Where(p => p.Status is PunchStatus.Approved or PunchStatus.Rejected).Select(p => p.PunchId).Distinct().ToList();
        if (reviewed.Count == 0)
            return new Dictionary<long, ReviewInfo>();

        var history = await _punchRepository.ListStatusHistoriesAsync(reviewed);
        var userIds = history.Select(c => c.ChangedByUserId).Distinct().ToList();
        var names = userIds.Count == 0
            ? new Dictionary<long, string>()
            : (await _userRepository.GetByIdsAsync(userIds)).ToDictionary(u => u.UserId, u => u.Name);
        return PunchMapper.Reviews(history, names);
    }

    private static string ParseType(string? type)
    {
        if (string.IsNullOrWhiteSpace(type))
            return PanelQuery.TYPE_ALL;
        var normalized = type.Trim().ToLowerInvariant();
        return normalized is PanelQuery.TYPE_ALL or PanelQuery.TYPE_MISSING or PanelQuery.TYPE_PENDING or PanelQuery.TYPE_INCOMPLETE
            ? normalized
            : throw new Exceptions.ValidationException("type", "Tipo inválido. Use all, missing, pending ou incomplete.");
    }

    private async Task<Company> RequireCompanyAsync(long companyId) =>
        await _companyRepository.GetByIdAsync(companyId)
        ?? throw new NotFoundException(AccessContext.COMPANY_NOT_FOUND_MESSAGE);
}
