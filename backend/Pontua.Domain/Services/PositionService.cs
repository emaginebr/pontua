using FluentValidation;
using Microsoft.Extensions.Logging;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Validators;
using Pontua.DTO.Positions;
using Pontua.DTO.Schedules;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>
/// Cargos e jornadas dos cargos (FR-008 a FR-012). Jornadas são versionadas por vigência (R-08): alterar =
/// inserir nova versão; só versões de hoje em diante podem ser substituídas. Limite de cargos do plano (004 › R-11 a
/// R-13): criar e desarquivar passam pelo <see cref="IPlanLimitGuard"/>; cargo arquivado é somente leitura; excluir só
/// cargo que nunca teve colaborador.
/// </summary>
public class PositionService : IPositionService
{
    public const string POSITION_NOT_FOUND_MESSAGE = "Cargo não encontrado.";
    public const string DUPLICATE_NAME_MESSAGE = "Já existe um cargo com este nome nesta empresa.";
    public const string PAST_EFFECTIVE_FROM_MESSAGE = "A vigência da jornada não pode ser uma data passada.";
    public const string HAS_ACTIVE_MEMBERS_MESSAGE =
        "O cargo tem membros ativos vinculados. Mova-os para outro cargo antes de excluí-lo.";
    public const string HAS_HISTORY_MESSAGE =
        "Este cargo já teve colaboradores e não pode ser excluído. Arquive-o para tirá-lo do limite.";
    public const string ARCHIVED_MESSAGE = "Este cargo está arquivado.";
    public const string HAS_MEMBERS_ARCHIVE_MESSAGE =
        "Este cargo tem colaboradores. Troque o cargo deles antes de arquivar.";
    public const string DUPLICATE_ARCHIVED_NAME_MESSAGE =
        "Já existe um cargo arquivado com este nome. Desarquive-o para usá-lo novamente.";
    public const string INVALID_STATUS_MESSAGE = "Situação inválida. Use active, archived ou all.";

    public const string STATUS_ACTIVE = "active";
    public const string STATUS_ARCHIVED = "archived";
    public const string STATUS_ALL = "all";

    private readonly IPositionRepository<Position> _positionRepository;
    private readonly IScheduleRepository<Schedule> _scheduleRepository;
    private readonly IMemberRepository<Member, MemberPosition> _memberRepository;
    private readonly ICompanyRepository<Company> _companyRepository;
    private readonly IInvitationRepository<Invitation> _invitationRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICompanyAccessPolicy _accessPolicy;
    private readonly IPlanLimitGuard _planLimitGuard;
    private readonly ICompanyClock _companyClock;
    private readonly IClock _clock;
    private readonly IValidator<PositionInsertInfo> _insertValidator;
    private readonly IValidator<PositionUpdateInfo> _updateValidator;
    private readonly IValidator<ScheduleInput> _scheduleValidator;
    private readonly ILogger<PositionService> _logger;

    public PositionService(
        IPositionRepository<Position> positionRepository,
        IScheduleRepository<Schedule> scheduleRepository,
        IMemberRepository<Member, MemberPosition> memberRepository,
        ICompanyRepository<Company> companyRepository,
        IInvitationRepository<Invitation> invitationRepository,
        IUnitOfWork unitOfWork,
        ICompanyAccessPolicy accessPolicy,
        IPlanLimitGuard planLimitGuard,
        ICompanyClock companyClock,
        IClock clock,
        IValidator<PositionInsertInfo> insertValidator,
        IValidator<PositionUpdateInfo> updateValidator,
        IValidator<ScheduleInput> scheduleValidator,
        ILogger<PositionService> logger)
    {
        _positionRepository = positionRepository;
        _scheduleRepository = scheduleRepository;
        _memberRepository = memberRepository;
        _companyRepository = companyRepository;
        _invitationRepository = invitationRepository;
        _unitOfWork = unitOfWork;
        _accessPolicy = accessPolicy;
        _planLimitGuard = planLimitGuard;
        _companyClock = companyClock;
        _clock = clock;
        _insertValidator = insertValidator;
        _updateValidator = updateValidator;
        _scheduleValidator = scheduleValidator;
        _logger = logger;
    }

    public async Task<List<PositionInfo>> ListAsync(long companyId, long userId, string? status = null)
    {
        await _accessPolicy.RequireMemberAsync(companyId, userId);
        var statusFilter = ParseStatusFilter(status);
        var company = await RequireCompanyAsync(companyId);
        var today = _companyClock.TodayLocal(company.TimeZone);

        var positions = (await _positionRepository.ListByCompanyAsync(companyId))
            .Where(p => statusFilter == STATUS_ALL || p.IsArchived == (statusFilter == STATUS_ARCHIVED))
            .ToList();
        if (positions.Count == 0)
            return new List<PositionInfo>();

        var schedules = (await _scheduleRepository.ListByPositionsAsync(positions.Select(p => p.PositionId)))
            .GroupBy(s => s.PositionId!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());
        var activeMembers = await CountActiveMembersAsync(companyId, today);
        // Uma consulta para todos os cargos da página (sem N+1).
        var withHistory = await _positionRepository.ListWithMemberHistoryAsync(positions.Select(p => p.PositionId));

        return positions
            .Select(position => ToInfo(
                position,
                schedules.GetValueOrDefault(position.PositionId) ?? new List<Schedule>(),
                activeMembers.GetValueOrDefault(position.PositionId),
                withHistory.Contains(position.PositionId),
                today,
                company.TimeZone,
                includeHistory: false))
            .ToList();
    }

    public async Task<PositionInfo> GetAsync(long companyId, long userId, long positionId)
    {
        await _accessPolicy.RequireMemberAsync(companyId, userId);
        var position = await RequirePositionAsync(companyId, positionId);
        return await BuildInfoAsync(position, includeHistory: true);
    }

    public async Task<PositionInfo> CreateAsync(long companyId, long userId, PositionInsertInfo info)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        await _insertValidator.EnsureValidAsync(info);

        var name = info.Name.Trim();
        // O nome continua reservado pelo cargo arquivado: a orientação é desarquivá-lo (data-model › Adendo de cargos).
        var homonym = await _positionRepository.GetByNameAsync(companyId, name);
        if (homonym != null)
            throw new ConflictException(homonym.IsArchived ? DUPLICATE_ARCHIVED_NAME_MESSAGE : DUPLICATE_NAME_MESSAGE);

        var company = await RequireCompanyAsync(companyId);
        var today = _companyClock.TodayLocal(company.TimeZone);
        var now = _clock.UtcNow;

        Position position;
        Schedule schedule;
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            // Limite de cargos do plano sob a trava da assinatura (FR-007a, R-13): criações simultâneas não passam do limite.
            await _planLimitGuard.EnsureCanAddPositionAsync(companyId);

            position = await _positionRepository.InsertAsync(new Position
            {
                CompanyId = companyId,
                Name = name,
                CreatedAt = now,
                UpdatedAt = now
            });

            // Todo cargo nasce com uma versão vigente a partir da data de criação (data-model.md › schedules).
            schedule = await _scheduleRepository.InsertAsync(ScheduleFactory.Create(
                info.Schedule!,
                companyId,
                positionId: position.PositionId,
                memberId: null,
                effectiveFrom: today,
                createdByUserId: userId,
                utcNow: now));

            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }

        _logger.LogInformation("Cargo {PositionId} criado na empresa {CompanyId} pelo usuário {UserId}.",
            position.PositionId, companyId, userId);
        return ToInfo(position, new List<Schedule> { schedule }, activeMembers: 0, hasMemberHistory: false, today, company.TimeZone,
            includeHistory: false);
    }

    public async Task<PositionInfo> UpdateAsync(long companyId, long userId, long positionId, PositionUpdateInfo info)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        await _updateValidator.EnsureValidAsync(info);

        var position = await RequireEditablePositionAsync(companyId, positionId);
        var name = info.Name.Trim();
        if (await _positionRepository.ExistsNameAsync(companyId, name, exceptPositionId: positionId))
            throw new ConflictException(DUPLICATE_NAME_MESSAGE);

        position.Name = name;
        position.UpdatedAt = _clock.UtcNow;
        position = await _positionRepository.UpdateAsync(position);

        return await BuildInfoAsync(position, includeHistory: false);
    }

    public async Task<ScheduleInfo> SaveScheduleAsync(long companyId, long userId, long positionId, ScheduleInput input)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        await _scheduleValidator.EnsureValidAsync(input);

        var position = await RequireEditablePositionAsync(companyId, positionId);
        var today = await TodayAsync(companyId);
        var effectiveFrom = input.EffectiveFrom ?? today;
        // Versões passadas são imutáveis: dias já vividos continuam avaliados pela jornada da época (FR-012).
        if (effectiveFrom < today)
            throw new BusinessRuleException(PAST_EFFECTIVE_FROM_MESSAGE);

        var now = _clock.UtcNow;
        Schedule schedule;
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            // Mesma vigência (hoje ou futura) → substitui a versão (R-08).
            var existing = await _scheduleRepository.GetByPositionAndDateAsync(position.PositionId, effectiveFrom);
            if (existing != null)
                await _scheduleRepository.DeleteAsync(existing.ScheduleId);

            schedule = await _scheduleRepository.InsertAsync(ScheduleFactory.Create(
                input,
                companyId,
                positionId: position.PositionId,
                memberId: null,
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

        _logger.LogInformation("Jornada do cargo {PositionId} gravada com vigência {EffectiveFrom} pelo usuário {UserId}.",
            position.PositionId, effectiveFrom, userId);
        return ScheduleFactory.ToInfo(schedule);
    }

    public async Task DeleteAsync(long companyId, long userId, long positionId)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        var position = await RequirePositionAsync(companyId, positionId);

        // Membros ativos têm prioridade na mensagem: a ação esperada é movê-los (FR-008).
        var today = await TodayAsync(companyId);
        var activeMembers = await CountActiveMembersAsync(companyId, today);
        if (activeMembers.GetValueOrDefault(position.PositionId) > 0)
            throw new BusinessRuleException(HAS_ACTIVE_MEMBERS_MESSAGE);

        // Quem já esteve no cargo (em qualquer data) mantém o histórico: só arquivar (004 › R-12, FR-006b).
        if (await _positionRepository.HasMemberHistoryAsync(position.PositionId))
            throw new ConflictException(HAS_HISTORY_MESSAGE);

        // Convites do cargo (qualquer status) e versões de jornada saem junto, na mesma transação.
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            await _positionRepository.DeleteAsync(position.PositionId);
            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }

        _logger.LogInformation("Cargo {PositionId} excluído da empresa {CompanyId} pelo usuário {UserId}.",
            position.PositionId, companyId, userId);
    }

    public async Task ArchiveAsync(long companyId, long userId, long positionId)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        var position = await RequirePositionAsync(companyId, positionId);
        if (position.IsArchived)
            return;

        // Ninguém pode estar no cargo hoje nem ter vínculo agendado para depois (FR-006c, R-11).
        var today = await TodayAsync(companyId);
        if (await HasCurrentOrScheduledMembersAsync(companyId, position.PositionId, today))
            throw new BusinessRuleException(HAS_MEMBERS_ARCHIVE_MESSAGE);

        var now = _clock.UtcNow;
        int revoked;
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            position.ArchivedAt = now;
            position.ArchivedByUserId = userId;
            position.UpdatedAt = now;
            await _positionRepository.UpdateAsync(position);

            // Convites ativos do cargo deixam de valer (e de reservar vagas).
            revoked = await _invitationRepository.RevokeActiveByPositionAsync(position.PositionId, now);

            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }

        _logger.LogInformation("Cargo {PositionId} arquivado na empresa {CompanyId} pelo usuário {UserId} ({Revoked} convite(s) revogado(s)).",
            position.PositionId, companyId, userId, revoked);
    }

    public async Task UnarchiveAsync(long companyId, long userId, long positionId)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        var position = await RequirePositionAsync(companyId, positionId);
        if (!position.IsArchived)
            return;

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            // Volta a contar no limite: mesma checagem da criação, sob a trava da assinatura (R-13).
            await _planLimitGuard.EnsureCanAddPositionAsync(companyId);

            position.ArchivedAt = null;
            position.ArchivedByUserId = null;
            position.UpdatedAt = _clock.UtcNow;
            await _positionRepository.UpdateAsync(position);

            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }

        _logger.LogInformation("Cargo {PositionId} desarquivado na empresa {CompanyId} pelo usuário {UserId}.",
            position.PositionId, companyId, userId);
    }

    /// <summary>
    /// Recusa (422) cargo arquivado nas ações que o usariam ou alterariam: renomear, jornada, convite e troca de cargo
    /// (004 › R-11). Também usado por <see cref="InvitationService"/> e <see cref="MemberService"/>.
    /// </summary>
    public static void EnsureNotArchived(Position position)
    {
        if (position.IsArchived)
            throw new PositionArchivedException(ARCHIVED_MESSAGE);
    }

    private async Task<Position> RequirePositionAsync(long companyId, long positionId) =>
        await _positionRepository.GetByIdAsync(companyId, positionId)
        ?? throw new NotFoundException(POSITION_NOT_FOUND_MESSAGE);

    private async Task<Position> RequireEditablePositionAsync(long companyId, long positionId)
    {
        var position = await RequirePositionAsync(companyId, positionId);
        EnsureNotArchived(position);
        return position;
    }

    private async Task<Company> RequireCompanyAsync(long companyId) =>
        await _companyRepository.GetByIdAsync(companyId)
        ?? throw new NotFoundException(AccessContext.COMPANY_NOT_FOUND_MESSAGE);

    private async Task<DateOnly> TodayAsync(long companyId)
    {
        var company = await RequireCompanyAsync(companyId);
        return _companyClock.TodayLocal(company.TimeZone);
    }

    private async Task<PositionInfo> BuildInfoAsync(Position position, bool includeHistory)
    {
        var company = await RequireCompanyAsync(position.CompanyId);
        var today = _companyClock.TodayLocal(company.TimeZone);
        var schedules = await _scheduleRepository.ListByPositionsAsync(new[] { position.PositionId });
        var activeMembers = await CountActiveMembersAsync(position.CompanyId, today);
        var hasMemberHistory = await _positionRepository.HasMemberHistoryAsync(position.PositionId);
        return ToInfo(position, schedules, activeMembers.GetValueOrDefault(position.PositionId), hasMemberHistory, today,
            company.TimeZone, includeHistory);
    }

    /// <summary><c>null</c>/vazio → <c>active</c>; aceita <c>active</c>, <c>archived</c> e <c>all</c>; outro valor → 400.</summary>
    private static string ParseStatusFilter(string? status)
    {
        if (string.IsNullOrWhiteSpace(status))
            return STATUS_ACTIVE;
        var normalized = status.Trim().ToLowerInvariant();
        if (normalized is not (STATUS_ACTIVE or STATUS_ARCHIVED or STATUS_ALL))
            throw new Exceptions.ValidationException("status", INVALID_STATUS_MESSAGE);
        return normalized;
    }

    /// <summary>
    /// Algum membro ativo está no cargo hoje (vínculo de maior vigência ≤ hoje) ou tem vínculo com o cargo a partir de
    /// uma data futura.
    /// </summary>
    private async Task<bool> HasCurrentOrScheduledMembersAsync(long companyId, long positionId, DateOnly today)
    {
        var activeMemberIds = (await _memberRepository.ListByCompanyAsync(companyId))
            .Where(m => m.IsActive)
            .Select(m => m.MemberId)
            .ToList();
        if (activeMemberIds.Count == 0)
            return false;

        return (await _memberRepository.ListPositionHistoryAsync(activeMemberIds))
            .GroupBy(mp => mp.MemberId)
            .Any(history =>
                history.Any(mp => mp.EffectiveFrom > today && mp.PositionId == positionId) ||
                history.Where(mp => mp.EffectiveFrom <= today).MaxBy(mp => mp.EffectiveFrom)?.PositionId == positionId);
    }

    /// <summary>Membros ativos por cargo vigente hoje (<c>member_positions</c> com maior vigência ≤ hoje).</summary>
    private async Task<Dictionary<long, int>> CountActiveMembersAsync(long companyId, DateOnly today)
    {
        var activeMemberIds = (await _memberRepository.ListByCompanyAsync(companyId))
            .Where(m => m.IsActive)
            .Select(m => m.MemberId)
            .ToList();
        if (activeMemberIds.Count == 0)
            return new Dictionary<long, int>();

        return (await _memberRepository.ListPositionHistoryAsync(activeMemberIds))
            .Where(mp => mp.EffectiveFrom <= today)
            .GroupBy(mp => mp.MemberId)
            .Select(g => g.MaxBy(mp => mp.EffectiveFrom)!.PositionId)
            .GroupBy(positionId => positionId)
            .ToDictionary(g => g.Key, g => g.Count());
    }

    private PositionInfo ToInfo(
        Position position,
        IReadOnlyCollection<Schedule> schedules,
        int activeMembers,
        bool hasMemberHistory,
        DateOnly today,
        string timeZone,
        bool includeHistory)
    {
        var current = ScheduleFactory.CurrentOn(schedules, today);
        return new PositionInfo
        {
            PositionId = position.PositionId,
            Name = position.Name,
            ActiveMembers = activeMembers,
            HasMemberHistory = hasMemberHistory,
            ArchivedAt = position.ArchivedAt == null ? null : _companyClock.LocalDate(position.ArchivedAt.Value, timeZone),
            RecordsPunches = current?.RecordsPunches ?? true,
            CurrentSchedule = current == null ? null : ScheduleFactory.ToInfo(current),
            ScheduleHistory = includeHistory
                ? schedules.OrderByDescending(s => s.EffectiveFrom).Select(ScheduleFactory.ToInfo).ToList()
                : null
        };
    }
}
