using FluentValidation;
using Microsoft.Extensions.Logging;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Validators;
using Pontua.DTO.Members;
using Pontua.DTO.Positions;
using Pontua.DTO.Schedules;
using Pontua.DTO.Teams;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>
/// Membros da empresa (FR-011, FR-012, FR-015): consultas com cargo, jornada e equipes vigentes hoje e as operações
/// administrativas do responsável (cargo com vigência, jornada própria, desativação/reativação). O escopo do gerente
/// são os colaboradores das equipes que ele gerencia (R-06 da 003).
/// </summary>
public class MemberService : IMemberService
{
    public const string MEMBER_NOT_FOUND_MESSAGE = "Membro não encontrado.";
    public const string REACTIVATE_ARCHIVED_POSITION_MESSAGE =
        "O cargo deste membro está arquivado. Desarquive o cargo ou escolha outro cargo antes de reativar.";
    public const string PAST_EFFECTIVE_FROM_MESSAGE = "A vigência não pode ser uma data passada.";
    public const string DEACTIVATE_OWNER_MESSAGE =
        "O responsável pela empresa não pode ser desativado. Transfira a responsabilidade antes.";
    public const string NO_PUNCH_OWN_SCHEDULE_MESSAGE =
        "O cargo do membro não registra ponto nesta data; não é possível definir uma jornada própria.";
    public const string OWN_SCHEDULE_RECORDS_PUNCHES_MESSAGE =
        "A jornada própria do membro sempre registra ponto; use a opção no cargo.";
    public const string CHANGE_POSITION_FORBIDDEN_MESSAGE =
        "Você não pode alterar o cargo deste membro. Gerentes não alteram o próprio cargo, o do responsável nem o de outro gerente da equipe.";

    private readonly IMemberRepository<Member, MemberPosition> _memberRepository;
    private readonly IScheduleRepository<Schedule> _scheduleRepository;
    private readonly IPositionRepository<Position> _positionRepository;
    private readonly ITeamRepository<Team, TeamMember, TeamManager> _teamRepository;
    private readonly ICompanyRepository<Company> _companyRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICompanyAccessPolicy _accessPolicy;
    private readonly IPlanLimitGuard _planLimitGuard;
    private readonly IScheduleResolver _scheduleResolver;
    private readonly ICompanyClock _companyClock;
    private readonly IClock _clock;
    private readonly IValidator<MemberPositionUpdateInfo> _positionValidator;
    private readonly IValidator<ScheduleInput> _scheduleValidator;
    private readonly ILogger<MemberService> _logger;

    public MemberService(
        IMemberRepository<Member, MemberPosition> memberRepository,
        IScheduleRepository<Schedule> scheduleRepository,
        IPositionRepository<Position> positionRepository,
        ITeamRepository<Team, TeamMember, TeamManager> teamRepository,
        ICompanyRepository<Company> companyRepository,
        IUnitOfWork unitOfWork,
        ICompanyAccessPolicy accessPolicy,
        IPlanLimitGuard planLimitGuard,
        IScheduleResolver scheduleResolver,
        ICompanyClock companyClock,
        IClock clock,
        IValidator<MemberPositionUpdateInfo> positionValidator,
        IValidator<ScheduleInput> scheduleValidator,
        ILogger<MemberService> logger)
    {
        _memberRepository = memberRepository;
        _scheduleRepository = scheduleRepository;
        _positionRepository = positionRepository;
        _teamRepository = teamRepository;
        _companyRepository = companyRepository;
        _unitOfWork = unitOfWork;
        _accessPolicy = accessPolicy;
        _planLimitGuard = planLimitGuard;
        _scheduleResolver = scheduleResolver;
        _companyClock = companyClock;
        _clock = clock;
        _positionValidator = positionValidator;
        _scheduleValidator = scheduleValidator;
        _logger = logger;
    }

    // ---------- Consultas ----------

    public async Task<List<MemberInfo>> ListAsync(long companyId, long userId, string? status, long? positionId, long? teamId = null)
    {
        var access = await _accessPolicy.RequireMemberAsync(companyId, userId);
        if (!access.CanSuperviseAnyone)
            throw new ForbiddenException("Somente o responsável ou um gerente de equipe pode listar os membros.");
        var statusFilter = ParseStatus(status);

        var company = await RequireCompanyAsync(companyId);
        var today = _companyClock.TodayLocal(company.TimeZone);

        // Escopo do gerente (R-06 da 003): só os colaboradores ativos das equipes que ele gerencia.
        var supervised = await _accessPolicy.SupervisedMemberIdsAsync(access);

        // Filtro por equipe: o responsável, qualquer equipe; o gerente, só as que gerencia (403). Colaboradores atuais.
        HashSet<long>? teamMembers = null;
        if (teamId != null)
        {
            var team = await _accessPolicy.RequireManagesTeamAsync(access, teamId.Value);
            teamMembers = (await _teamRepository.ListActiveCollaboratorsAsync(new[] { team.TeamId }))
                .Select(l => l.MemberId)
                .ToHashSet();
        }

        var members = (await _memberRepository.ListByCompanyAsync(companyId))
            .Where(m => statusFilter == MemberInfo.STATUS_ALL
                        || (statusFilter == MemberInfo.STATUS_ACTIVE ? m.IsActive : !m.IsActive))
            .Where(m => supervised == null || supervised.Contains(m.MemberId))
            .Where(m => teamMembers == null || teamMembers.Contains(m.MemberId))
            .ToList();
        if (members.Count == 0)
            return new List<MemberInfo>();

        var versions = await ScheduleVersions.LoadAsync(_memberRepository, _scheduleRepository, members.Select(m => m.MemberId));
        var currentPositions = CurrentPositions(versions.MemberPositions, today);
        if (positionId != null)
        {
            members = members
                .Where(m => currentPositions.TryGetValue(m.MemberId, out var mp) && mp.PositionId == positionId)
                .ToList();
        }

        var teams = await TeamLinksAsync(members.Select(m => m.MemberId));
        return members.Select(member => ToInfo(member, company, versions, currentPositions, teams, today)).ToList();
    }

    public async Task<MemberInfo> GetMeAsync(long companyId, long userId)
    {
        var access = await _accessPolicy.RequireMemberAsync(companyId, userId);
        var company = await RequireCompanyAsync(companyId);
        var member = await RequireTargetAsync(companyId, access.MemberId!.Value);

        var today = _companyClock.TodayLocal(company.TimeZone);
        var versions = await ScheduleVersions.LoadAsync(_memberRepository, _scheduleRepository, new[] { member.MemberId });
        var teams = await TeamLinksAsync(new[] { member.MemberId });
        return ToInfo(member, company, versions, CurrentPositions(versions.MemberPositions, today), teams, today);
    }

    public async Task<MemberInfo> GetAsync(long companyId, long userId, long memberId)
    {
        var access = await _accessPolicy.RequireMemberAsync(companyId, userId);
        var company = await RequireCompanyAsync(companyId);
        var today = _companyClock.TodayLocal(company.TimeZone);
        await _accessPolicy.RequireSelfOrSuperviseAsync(access, memberId);

        var member = await RequireTargetAsync(companyId, memberId);
        return await BuildDetailAsync(member, company, today);
    }

    // ---------- Administração (responsável; troca de cargo também pelo gerente) ----------

    public async Task<MemberInfo> ChangePositionAsync(long companyId, long userId, long memberId, MemberPositionUpdateInfo info)
    {
        // Responsável ou gerente de uma equipe do alvo, exceto si mesmo, o responsável e outro gerente da equipe (FR-014).
        var access = await _accessPolicy.RequireMemberAsync(companyId, userId);
        if (!await _accessPolicy.CanChangePositionAsync(access, memberId))
            throw new ForbiddenException(CHANGE_POSITION_FORBIDDEN_MESSAGE);
        await _positionValidator.EnsureValidAsync(info);

        var company = await RequireCompanyAsync(companyId);
        var today = _companyClock.TodayLocal(company.TimeZone);
        var member = await RequireTargetAsync(companyId, memberId);
        var position = await _positionRepository.GetByIdAsync(companyId, info.PositionId!.Value)
            ?? throw new NotFoundException(PositionService.POSITION_NOT_FOUND_MESSAGE);
        // Cargo arquivado não recebe membros (004 › R-11).
        PositionService.EnsureNotArchived(position);
        var effectiveFrom = RequireNotPast(info.EffectiveFrom, today);

        // Nova vigência: dias anteriores continuam avaliados pelo cargo da época (FR-012). Mesma data → substitui.
        await _memberRepository.UpsertPositionAsync(new MemberPosition
        {
            MemberId = member.MemberId,
            PositionId = position.PositionId,
            EffectiveFrom = effectiveFrom,
            CreatedByUserId = userId,
            CreatedAt = _clock.UtcNow
        });

        _logger.LogInformation("Cargo do membro {MemberId} na empresa {CompanyId} alterado para {PositionId} a partir de {EffectiveFrom} pelo usuário {UserId}.",
            member.MemberId, companyId, position.PositionId, effectiveFrom, userId);
        return await BuildDetailAsync(member, company, today);
    }

    public async Task<ScheduleInfo> SetOwnScheduleAsync(long companyId, long userId, long memberId, ScheduleInput input)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        if (!input.RecordsPunches)
            throw new Exceptions.ValidationException("recordsPunches", OWN_SCHEDULE_RECORDS_PUNCHES_MESSAGE);
        await _scheduleValidator.EnsureValidAsync(input);

        var company = await RequireCompanyAsync(companyId);
        var today = _companyClock.TodayLocal(company.TimeZone);
        var member = await RequireTargetAsync(companyId, memberId);
        var effectiveFrom = RequireNotPast(input.EffectiveFrom, today);
        var now = _clock.UtcNow;

        // Cargo sem ponto na vigência (R-01 da 003): o cargo manda e a jornada própria seria ignorada → 422.
        var positionId = await _memberRepository.GetPositionIdOnAsync(member.MemberId, effectiveFrom);
        if (positionId != null && !await _scheduleRepository.PositionRecordsPunchesOnAsync(positionId.Value, effectiveFrom))
            throw new BusinessRuleException(NO_PUNCH_OWN_SCHEDULE_MESSAGE);

        Schedule schedule;
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            // Mesma vigência (hoje ou futura) → substitui a versão (R-08).
            var existing = await _scheduleRepository.GetByMemberAndDateAsync(member.MemberId, effectiveFrom);
            if (existing != null)
                await _scheduleRepository.DeleteAsync(existing.ScheduleId);

            schedule = await _scheduleRepository.InsertAsync(ScheduleFactory.Create(
                input,
                companyId,
                positionId: null,
                memberId: member.MemberId,
                effectiveFrom: effectiveFrom,
                createdByUserId: userId,
                utcNow: now));

            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }

        _logger.LogInformation("Jornada própria do membro {MemberId} na empresa {CompanyId} gravada com vigência {EffectiveFrom} pelo usuário {UserId}.",
            member.MemberId, companyId, effectiveFrom, userId);
        return ScheduleFactory.ToInfo(schedule);
    }

    public async Task ClearOwnScheduleAsync(long companyId, long userId, long memberId, DateOnly? effectiveFrom)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);

        var company = await RequireCompanyAsync(companyId);
        var today = _companyClock.TodayLocal(company.TimeZone);
        var member = await RequireTargetAsync(companyId, memberId);
        var from = RequireNotPast(effectiveFrom, today);
        var now = _clock.UtcNow;

        var own = await _scheduleRepository.ListByMembersAsync(new[] { member.MemberId });
        var previous = own.Where(s => s.EffectiveFrom < from).MaxBy(s => s.EffectiveFrom);

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            // Versões da data em diante ainda não vigoraram (from ≥ hoje): são descartadas.
            foreach (var version in own.Where(s => s.EffectiveFrom >= from))
                await _scheduleRepository.DeleteAsync(version.ScheduleId);

            // Se até a data valia uma jornada própria, uma versão inherits_position a encerra (R-08).
            if (previous is { InheritsPosition: false })
                await _scheduleRepository.InsertAsync(ScheduleFactory.InheritPosition(companyId, member.MemberId, from, userId, now));

            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }

        _logger.LogInformation("Membro {MemberId} na empresa {CompanyId} volta à jornada do cargo a partir de {EffectiveFrom} (usuário {UserId}).",
            member.MemberId, companyId, from, userId);
    }

    public async Task DeactivateAsync(long companyId, long userId, long memberId)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        var company = await RequireCompanyAsync(companyId);
        var member = await RequireTargetAsync(companyId, memberId);

        if (member.UserId == company.OwnerUserId)
            throw new BusinessRuleException(DEACTIVATE_OWNER_MESSAGE);
        if (!member.IsActive)
            return;

        var now = _clock.UtcNow;
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            // Desativar encerra também os vínculos de equipe e de gerência (FR-010).
            member.Status = MemberStatus.Inactive;
            member.DeactivatedAt = now;
            member.UpdatedAt = now;
            await _memberRepository.UpdateAsync(member);
            await _teamRepository.RemoveAllLinksOfMemberAsync(member.MemberId, userId, now);

            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }

        _logger.LogInformation("Membro {MemberId} desativado na empresa {CompanyId} pelo usuário {UserId}.", member.MemberId, companyId, userId);
    }

    public async Task ReactivateAsync(long companyId, long userId, long memberId)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        var company = await RequireCompanyAsync(companyId);
        var member = await RequireTargetAsync(companyId, memberId);
        if (member.IsActive)
            return;

        // Cargo arquivado não tem membros ativos (004 › R-11): o cargo vigente na data da reativação precisa estar ativo.
        var today = _companyClock.TodayLocal(company.TimeZone);
        var positionId = await _memberRepository.GetPositionIdOnAsync(member.MemberId, today);
        if (positionId != null && (await _positionRepository.GetByIdAsync(companyId, positionId.Value))?.IsArchived == true)
            throw new PositionArchivedException(REACTIVATE_ARCHIVED_POSITION_MESSAGE);

        var now = _clock.UtcNow;
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            // Reativar ocupa uma vaga do plano (FR-008); a trava da assinatura serializa com aceites e convites.
            await _planLimitGuard.EnsureCanAddMembersAsync(companyId, 1);

            member.Status = MemberStatus.Active;
            member.DeactivatedAt = null;
            member.ActiveSince = _companyClock.TodayLocal(company.TimeZone);
            member.UpdatedAt = now;
            await _memberRepository.UpdateAsync(member);

            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }

        _logger.LogInformation("Membro {MemberId} reativado na empresa {CompanyId} pelo usuário {UserId} (ativo desde {ActiveSince}).",
            member.MemberId, companyId, userId, member.ActiveSince);
    }

    // ---------- Auxiliares ----------

    private async Task<MemberInfo> BuildDetailAsync(Member member, Company company, DateOnly today)
    {
        var versions = await ScheduleVersions.LoadAsync(_memberRepository, _scheduleRepository, new[] { member.MemberId });
        var teams = await TeamLinksAsync(new[] { member.MemberId });
        var info = ToInfo(member, company, versions, CurrentPositions(versions.MemberPositions, today), teams, today);

        info.PositionHistory = versions.MemberPositions
            .Where(mp => mp.MemberId == member.MemberId)
            .OrderByDescending(mp => mp.EffectiveFrom)
            .Select(mp => new MemberPositionInfo
            {
                PositionId = mp.PositionId,
                Name = mp.Position?.Name ?? string.Empty,
                EffectiveFrom = mp.EffectiveFrom
            })
            .ToList();
        info.ScheduleHistory = versions.Schedules
            .Where(s => s.MemberId == member.MemberId)
            .OrderByDescending(s => s.EffectiveFrom)
            .Select(ScheduleFactory.ToInfo)
            .ToList();
        return info;
    }

    /// <summary>Equipes ativas (colaborador e gerente) dos membros, em lote.</summary>
    private async Task<MemberTeams> TeamLinksAsync(IEnumerable<long> memberIds)
    {
        var ids = memberIds.Distinct().ToList();
        var collaborator = await _teamRepository.ListCollaboratorLinksOfMembersAsync(ids);
        var manager = await _teamRepository.ListManagerLinksOfMembersAsync(ids);
        return new MemberTeams(
            collaborator.GroupBy(l => l.MemberId).ToDictionary(g => g.Key, g => ToTeamRefs(g.Select(l => l.Team))),
            manager.GroupBy(l => l.MemberId).ToDictionary(g => g.Key, g => ToTeamRefs(g.Select(l => l.Team))));
    }

    /// <summary>Equipes como <see cref="TeamRef"/>, sem repetição, por nome (reaproveitado pelo painel de aprovações).</summary>
    internal static List<TeamRef> ToTeamRefs(IEnumerable<Team?> teams) =>
        teams
            .Where(t => t != null)
            .DistinctBy(t => t!.TeamId)
            .Select(t => new TeamRef { TeamId = t!.TeamId, Name = t.Name })
            .OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(t => t.TeamId)
            .ToList();

    private sealed record MemberTeams(
        IReadOnlyDictionary<long, List<TeamRef>> Collaborator,
        IReadOnlyDictionary<long, List<TeamRef>> Manager);

    private MemberInfo ToInfo(
        Member member,
        Company company,
        ScheduleVersions versions,
        IReadOnlyDictionary<long, MemberPosition> currentPositions,
        MemberTeams teams,
        DateOnly today)
    {
        // Só a jornada vigente (id e se é própria) é exibida: o feriado (014) não muda a jornada, só o dia — as
        // versões daqui não carregam calendário (sem consulta extra) e o resolver devolve a mesma jornada.
        var resolved = _scheduleResolver.Resolve(member.MemberId, today, versions.MemberPositions, versions.Schedules, versions.Holidays);
        var schedule = resolved == null ? null : versions.Schedules.FirstOrDefault(s => s.ScheduleId == resolved.ScheduleId);
        var position = currentPositions.GetValueOrDefault(member.MemberId);

        return new MemberInfo
        {
            MemberId = member.MemberId,
            UserId = member.UserId,
            Name = member.User?.Name ?? string.Empty,
            Email = member.User?.Email ?? string.Empty,
            Status = ApiText.Of(member.Status),
            IsOwner = company.OwnerUserId == member.UserId,
            Teams = teams.Collaborator.GetValueOrDefault(member.MemberId) ?? new List<TeamRef>(),
            ManagedTeams = teams.Manager.GetValueOrDefault(member.MemberId) ?? new List<TeamRef>(),
            Position = position == null
                ? null
                : new PositionRef { PositionId = position.PositionId, Name = position.Position?.Name ?? string.Empty },
            HasOwnSchedule = resolved?.IsMemberSchedule ?? false,
            JoinedAt = member.JoinedAt,
            CurrentSchedule = schedule == null ? null : ScheduleFactory.ToInfo(schedule)
        };
    }

    /// <summary>Cargo vigente na data por membro (maior <c>effective_from ≤ data</c>).</summary>
    private static Dictionary<long, MemberPosition> CurrentPositions(IEnumerable<MemberPosition> history, DateOnly date) =>
        history
            .Where(mp => mp.EffectiveFrom <= date)
            .GroupBy(mp => mp.MemberId)
            .ToDictionary(g => g.Key, g => g.MaxBy(mp => mp.EffectiveFrom)!);

    /// <summary>Vigência informada ou hoje; data passada → 422 (versões passadas são imutáveis, FR-012).</summary>
    private static DateOnly RequireNotPast(DateOnly? effectiveFrom, DateOnly today)
    {
        var value = effectiveFrom ?? today;
        if (value < today)
            throw new BusinessRuleException(PAST_EFFECTIVE_FROM_MESSAGE);
        return value;
    }

    private static string ParseStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status))
            return MemberInfo.STATUS_ACTIVE;
        var normalized = status.Trim().ToLowerInvariant();
        return normalized is MemberInfo.STATUS_ACTIVE or MemberInfo.STATUS_INACTIVE or MemberInfo.STATUS_ALL
            ? normalized
            : throw new Exceptions.ValidationException("status", "Situação inválida. Use active, inactive ou all.");
    }

    private async Task<Member> RequireTargetAsync(long companyId, long memberId) =>
        await _memberRepository.GetByIdAsync(companyId, memberId)
        ?? throw new NotFoundException(MEMBER_NOT_FOUND_MESSAGE);

    private async Task<Company> RequireCompanyAsync(long companyId) =>
        await _companyRepository.GetByIdAsync(companyId)
        ?? throw new NotFoundException(AccessContext.COMPANY_NOT_FOUND_MESSAGE);
}
