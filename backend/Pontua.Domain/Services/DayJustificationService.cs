using FluentValidation;
using Microsoft.Extensions.Logging;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Validators;
using Pontua.DTO.Justifications;
using Pontua.DTO.Punches;
using Pontua.Infra.Interfaces.Repository;
using ValidationException = Pontua.Domain.Exceptions.ValidationException;

namespace Pontua.Domain.Services;

/// <summary>
/// Justificativas de dia (012). Permissões (R-04, FR-009) iguais às da análise de marcações
/// (<see cref="AccessPolicyExtensions.RequireCanReviewAsync"/>): dono para todos, inclusive ele mesmo; gerente só para
/// os colaboradores atuais das equipes que gerencia, nunca para si. No máximo uma ativa por membro e dia: checagem
/// prévia e, para corridas, o índice único parcial (violação → 409).
/// </summary>
public class DayJustificationService : IDayJustificationService
{
    public const string JUSTIFICATION_NOT_FOUND_MESSAGE = "Justificativa não encontrada.";
    public const string DUPLICATE_MESSAGE = "Já existe uma justificativa aguardando ou aprovada para este dia.";
    public const string OUTSIDE_MEMBERSHIP_MESSAGE = "A data está fora do período em que o colaborador esteve ativo.";
    public const string NOT_WORK_DAY_MESSAGE = "Este dia não é de trabalho na jornada do colaborador.";
    public const string HOLIDAY_MESSAGE = "Este dia é feriado para o colaborador.";
    public const string OWN_JUSTIFICATION_MESSAGE =
        "Gerentes não podem justificar nem analisar os próprios dias. Peça a justificativa pelo seu histórico; ela é analisada pelo responsável ou por outro gerente da equipe.";
    public const string CANCEL_FORBIDDEN_MESSAGE = "Você não pode remover esta justificativa.";

    private readonly IDayJustificationRepository<DayJustification> _justificationRepository;
    private readonly IMemberRepository<Member, MemberPosition> _memberRepository;
    private readonly IScheduleRepository<Schedule> _scheduleRepository;
    private readonly ICompanyRepository<Company> _companyRepository;
    private readonly ICompanyAccessPolicy _accessPolicy;
    private readonly IScheduleResolver _scheduleResolver;
    private readonly ICompanyClock _companyClock;
    private readonly IClock _clock;
    private readonly IValidator<DayJustificationInsertInfo> _insertValidator;
    private readonly IValidator<ReviewInsertInfo> _reviewValidator;
    private readonly ILogger<DayJustificationService> _logger;

    private readonly IHolidayCalendarLoader _holidayLoader;

    public DayJustificationService(
        IDayJustificationRepository<DayJustification> justificationRepository,
        IMemberRepository<Member, MemberPosition> memberRepository,
        IScheduleRepository<Schedule> scheduleRepository,
        ICompanyRepository<Company> companyRepository,
        ICompanyAccessPolicy accessPolicy,
        IScheduleResolver scheduleResolver,
        ICompanyClock companyClock,
        IClock clock,
        IValidator<DayJustificationInsertInfo> insertValidator,
        IValidator<ReviewInsertInfo> reviewValidator,
        ILogger<DayJustificationService> logger,
        IHolidayCalendarLoader holidayLoader)
    {
        _holidayLoader = holidayLoader;
        _justificationRepository = justificationRepository;
        _memberRepository = memberRepository;
        _scheduleRepository = scheduleRepository;
        _companyRepository = companyRepository;
        _accessPolicy = accessPolicy;
        _scheduleResolver = scheduleResolver;
        _companyClock = companyClock;
        _clock = clock;
        _insertValidator = insertValidator;
        _reviewValidator = reviewValidator;
        _logger = logger;
    }

    public async Task<DayJustificationInfo> CreateForSelfAsync(long companyId, long userId, DayJustificationInsertInfo info)
    {
        var access = await _accessPolicy.RequireMemberAsync(companyId, userId);
        await _insertValidator.EnsureValidAsync(info);
        var memberId = access.MemberId!.Value;
        // O dono aprova as próprias marcações; com a justificativa é igual (R-04). Os demais aguardam análise.
        return await CreateAsync(companyId, memberId, memberId, info, approved: access.IsOwner);
    }

    public async Task<DayJustificationInfo> CreateForMemberAsync(long companyId, long userId, long memberId, DayJustificationInsertInfo info)
    {
        var access = await _accessPolicy.RequireMemberAsync(companyId, userId);
        await _insertValidator.EnsureValidAsync(info);
        await _accessPolicy.RequireCanReviewAsync(access, memberId, OWN_JUSTIFICATION_MESSAGE);
        return await CreateAsync(companyId, memberId, access.MemberId!.Value, info, approved: true);
    }

    public Task<DayJustificationInfo> ApproveAsync(long companyId, long userId, long justificationId, ReviewInsertInfo? info) =>
        DecideAsync(companyId, userId, justificationId, info, approve: true);

    public Task<DayJustificationInfo> RejectAsync(long companyId, long userId, long justificationId, ReviewInsertInfo? info) =>
        DecideAsync(companyId, userId, justificationId, info, approve: false);

    public async Task<DayJustificationInfo> RemoveAsync(long companyId, long userId, long justificationId)
    {
        var access = await _accessPolicy.RequireMemberAsync(companyId, userId);
        var justification = await RequireJustificationAsync(companyId, justificationId);
        var ownMemberId = access.MemberId!.Value;

        // Autor cancela o próprio pedido aguardando; senão é remoção, que exige poder analisar o membro.
        var ownPendingRequest = justification.MemberId == ownMemberId
                                && justification.CreatedByMemberId == ownMemberId
                                && justification.Status == JustificationStatus.Pending;
        if (!ownPendingRequest)
            await _accessPolicy.RequireCanReviewAsync(access, justification.MemberId, CANCEL_FORBIDDEN_MESSAGE);

        justification.Cancel(ownMemberId, _clock.UtcNow);
        if (!await _justificationRepository.UpdateAsync(justification))
            throw new ConflictException(DayJustification.NOT_ACTIVE_MESSAGE);

        _logger.LogInformation(
            "Justificativa {JustificationId} do membro {MemberId} em {Date} cancelada pelo membro {ByMemberId} na empresa {CompanyId}.",
            justification.DayJustificationId, justification.MemberId, justification.WorkDate, ownMemberId, companyId);
        return await ToInfoAsync(companyId, justification);
    }

    private async Task<DayJustificationInfo> DecideAsync(long companyId, long userId, long justificationId, ReviewInsertInfo? info, bool approve)
    {
        var access = await _accessPolicy.RequireMemberAsync(companyId, userId);
        info ??= new ReviewInsertInfo();
        await _reviewValidator.EnsureValidAsync(info);

        var justification = await RequireJustificationAsync(companyId, justificationId);
        await _accessPolicy.RequireCanReviewAsync(access, justification.MemberId, OWN_JUSTIFICATION_MESSAGE);

        var reviewer = access.MemberId!.Value;
        var now = _clock.UtcNow;
        if (approve)
            justification.Approve(reviewer, info.Note, now);
        else
            justification.Reject(reviewer, info.Note, now);
        // Decisão simultânea: a gravação é condicionada ao status lido.
        if (!await _justificationRepository.UpdateAsync(justification))
            throw new ConflictException(DayJustification.NOT_PENDING_MESSAGE);

        _logger.LogInformation(
            "Justificativa {JustificationId} do membro {MemberId} em {Date}: {Status} pelo membro {ByMemberId} na empresa {CompanyId}.",
            justification.DayJustificationId, justification.MemberId, justification.WorkDate, justification.Status, reviewer, companyId);
        return await ToInfoAsync(companyId, justification);
    }

    private async Task<DayJustificationInfo> CreateAsync(
        long companyId, long memberId, long createdByMemberId, DayJustificationInsertInfo info, bool approved)
    {
        var date = info.Date!.Value;
        var company = await _companyRepository.GetByIdAsync(companyId)
            ?? throw new NotFoundException(AccessContext.COMPANY_NOT_FOUND_MESSAGE);
        var member = await _memberRepository.GetByIdAsync(companyId, memberId)
            ?? throw new NotFoundException(MemberService.MEMBER_NOT_FOUND_MESSAGE);

        // Dentro do vínculo (FR-010): entre a entrada e a saída do colaborador.
        if (!MemberActivity.IsActiveOn(member, date, company.TimeZone, _companyClock))
            throw new ValidationException("date", OUTSIDE_MEMBERSHIP_MESSAGE);

        // Dia de trabalho da jornada resolvida, com cargo que registra ponto (FR-010).
        // Feriado (014) já abona o dia: não há o que justificar.
        var versions = await ScheduleVersions.LoadAsync(
            _memberRepository, _scheduleRepository, new[] { memberId }, HolidayWindow.For(_holidayLoader, company, date, date));
        var schedule = _scheduleResolver.Resolve(memberId, date, versions.MemberPositions, versions.Schedules, versions.Holidays);
        if (schedule?.Holiday != null)
            throw new ValidationException("date", HOLIDAY_MESSAGE);
        if (schedule is not { IsWorkDay: true, RecordsPunches: true })
            throw new ValidationException("date", NOT_WORK_DAY_MESSAGE);

        if ((await _justificationRepository.ListActiveAsync(companyId, date, date, new[] { memberId })).Count > 0)
            throw new ConflictException(DUPLICATE_MESSAGE);

        var justification = DayJustification.Create(
            companyId, memberId, date, ParseType(info.Type), info.Note, createdByMemberId, approved, _clock.UtcNow,
            info.StartTime, info.EndTime);
        try
        {
            justification = await _justificationRepository.InsertAsync(justification);
        }
        catch (UniqueConstraintViolationException)
        {
            // Corrida: outra justificativa ativa foi gravada para o mesmo dia entre a checagem e a gravação.
            throw new ConflictException(DUPLICATE_MESSAGE);
        }

        _logger.LogInformation(
            "Justificativa {JustificationId} ({Type}, {Status}) registrada para o membro {MemberId} em {Date} pelo membro {ByMemberId} na empresa {CompanyId}.",
            justification.DayJustificationId, justification.Type, justification.Status, memberId, date, createdByMemberId, companyId);
        return await ToInfoAsync(companyId, justification);
    }

    private async Task<DayJustification> RequireJustificationAsync(long companyId, long justificationId) =>
        await _justificationRepository.GetByIdAsync(companyId, justificationId)
        ?? throw new NotFoundException(JUSTIFICATION_NOT_FOUND_MESSAGE);

    private async Task<DayJustificationInfo> ToInfoAsync(long companyId, DayJustification justification)
    {
        var names = await JustificationMapper.MemberNamesAsync(_memberRepository, companyId, new[] { justification });
        return JustificationMapper.ToInfo(justification, names);
    }

    private static JustificationType ParseType(string? type) => type switch
    {
        DayJustificationInfo.TYPE_DAY_OFF => JustificationType.DayOff,
        DayJustificationInfo.TYPE_HOLIDAY => JustificationType.Holiday,
        DayJustificationInfo.TYPE_MEDICAL => JustificationType.Medical,
        _ => throw new ValidationException("type", "Tipo inválido. Use dayOff, holiday ou medical.")
    };
}
