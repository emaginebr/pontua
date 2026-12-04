using FluentValidation;
using Microsoft.Extensions.Logging;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Validators;
using Pontua.DTO.Companies;
using Pontua.DTO.Teams;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>Criação, listagem, consulta, edição e transferência de responsabilidade de empresas (FR-004 a FR-007, R-16a).</summary>
public class CompanyService : ICompanyService
{
    /// <summary>Cargo criado automaticamente para o responsável (R-16a).</summary>
    public const string OWNER_POSITION_NAME = "Responsável";

    public const string TRANSFER_INACTIVE_TARGET_MESSAGE =
        "A responsabilidade só pode ser transferida para um membro ativo da empresa.";

    private readonly ICompanyRepository<Company> _companyRepository;
    private readonly IMemberRepository<Member, MemberPosition> _memberRepository;
    private readonly IPositionRepository<Position> _positionRepository;
    private readonly ITeamRepository<Team, TeamMember, TeamManager> _teamRepository;
    private readonly IScheduleRepository<Schedule> _scheduleRepository;
    private readonly IUserRepository<User> _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICompanyAccessPolicy _accessPolicy;
    private readonly ISubscriptionService _subscriptionService;
    private readonly ICompanyClock _companyClock;
    private readonly IClock _clock;
    private readonly IValidator<CompanyInsertInfo> _insertValidator;
    private readonly IValidator<CompanyUpdateInfo> _updateValidator;
    private readonly IValidator<TransferOwnershipInfo> _transferValidator;
    private readonly ILogger<CompanyService> _logger;

    public CompanyService(
        ICompanyRepository<Company> companyRepository,
        IMemberRepository<Member, MemberPosition> memberRepository,
        IPositionRepository<Position> positionRepository,
        ITeamRepository<Team, TeamMember, TeamManager> teamRepository,
        IScheduleRepository<Schedule> scheduleRepository,
        IUserRepository<User> userRepository,
        IUnitOfWork unitOfWork,
        ICompanyAccessPolicy accessPolicy,
        ISubscriptionService subscriptionService,
        ICompanyClock companyClock,
        IClock clock,
        IValidator<CompanyInsertInfo> insertValidator,
        IValidator<CompanyUpdateInfo> updateValidator,
        IValidator<TransferOwnershipInfo> transferValidator,
        ILogger<CompanyService> logger)
    {
        _companyRepository = companyRepository;
        _memberRepository = memberRepository;
        _positionRepository = positionRepository;
        _teamRepository = teamRepository;
        _scheduleRepository = scheduleRepository;
        _userRepository = userRepository;
        _unitOfWork = unitOfWork;
        _accessPolicy = accessPolicy;
        _subscriptionService = subscriptionService;
        _companyClock = companyClock;
        _clock = clock;
        _insertValidator = insertValidator;
        _updateValidator = updateValidator;
        _transferValidator = transferValidator;
        _logger = logger;
    }

    public async Task<List<CompanySummary>> ListAsync(long userId)
    {
        var members = (await _memberRepository.ListByUserAsync(userId)).Where(m => m.IsActive).ToList();
        if (members.Count == 0)
            return new List<CompanySummary>();

        var companies = (await _companyRepository.GetByIdsAsync(members.Select(m => m.CompanyId)))
            .ToDictionary(c => c.CompanyId);
        var history = (await _memberRepository.ListPositionHistoryAsync(members.Select(m => m.MemberId)))
            .GroupBy(mp => mp.MemberId)
            .ToDictionary(g => g.Key, g => g.ToList());
        var managers = (await _teamRepository.ListManagerLinksOfMembersAsync(members.Select(m => m.MemberId)))
            .Select(l => l.MemberId)
            .ToHashSet();

        var result = new List<CompanySummary>();
        foreach (var member in members)
        {
            if (!companies.TryGetValue(member.CompanyId, out var company))
                continue;

            var today = _companyClock.TodayLocal(company.TimeZone);
            var current = history.TryGetValue(member.MemberId, out var versions)
                ? versions.Where(mp => mp.EffectiveFrom <= today).MaxBy(mp => mp.EffectiveFrom)
                : null;

            result.Add(new CompanySummary
            {
                CompanyId = company.CompanyId,
                Name = company.Name,
                IsOwner = company.OwnerUserId == userId,
                ManagesTeams = managers.Contains(member.MemberId),
                MemberId = member.MemberId,
                PositionName = current?.Position?.Name
            });
        }

        return result.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(c => c.CompanyId).ToList();
    }

    public async Task<CompanyInfo> CreateAsync(long userId, CompanyInsertInfo info)
    {
        await _insertValidator.EnsureValidAsync(info);

        var user = await _userRepository.GetByIdAsync(userId) ?? throw new UnauthorizedException();
        var timeZone = string.IsNullOrEmpty(info.TimeZone) ? Company.DEFAULT_TIME_ZONE : info.TimeZone;
        var now = _clock.UtcNow;
        var today = _companyClock.TodayLocal(timeZone);

        Company company;
        Member owner;
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            company = await _companyRepository.InsertAsync(new Company
            {
                Name = info.Name.Trim(),
                Document = NormalizeDocument(info.Document),
                TimeZone = timeZone,
                ManualRetroDays = Company.DEFAULT_MANUAL_RETRO_DAYS,
                OwnerUserId = userId,
                LastNsr = 0,
                CreatedAt = now,
                UpdatedAt = now
            });

            // Toda empresa nova começa no Grátis (FR-003), na mesma transação.
            await _subscriptionService.CreateFreeAsync(company.CompanyId, now, userId);

            // 007 (R-08): primeira empresa criada durante o assistente de cadastro → retomada dos passos Plano/Pagamento.
            if (user.OnboardingCompletedAt == null && user.OnboardingCompanyId == null)
            {
                user.OnboardingCompanyId = company.CompanyId;
                user.UpdatedAt = now;
                await _userRepository.UpdateAsync(user);
            }

            owner = await _memberRepository.InsertAsync(new Member
            {
                CompanyId = company.CompanyId,
                UserId = userId,
                Status = MemberStatus.Active,
                JoinedAt = now,
                ActiveSince = today,
                CreatedAt = now,
                UpdatedAt = now
            });

            // Cargo inicial com a jornada semanal padrão, para o responsável marcar ponto de imediato (R-16a).
            var position = await _positionRepository.InsertAsync(new Position
            {
                CompanyId = company.CompanyId,
                Name = OWNER_POSITION_NAME,
                CreatedAt = now,
                UpdatedAt = now
            });

            await _scheduleRepository.InsertAsync(ScheduleFactory.Create(
                ScheduleFactory.DefaultWeekly(),
                company.CompanyId,
                positionId: position.PositionId,
                memberId: null,
                effectiveFrom: today,
                createdByUserId: userId,
                utcNow: now));

            await _memberRepository.UpsertPositionAsync(new MemberPosition
            {
                MemberId = owner.MemberId,
                PositionId = position.PositionId,
                EffectiveFrom = today,
                CreatedByUserId = userId,
                CreatedAt = now
            });

            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }

        _logger.LogInformation("Empresa {CompanyId} criada pelo usuário {UserId}.", company.CompanyId, userId);

        var access = new AccessContext
        {
            CompanyId = company.CompanyId,
            UserId = userId,
            MemberId = owner.MemberId,
            IsActive = true,
            IsOwner = true
        };
        var created = ToInfo(company, owner.MemberId, user, access, new List<TeamRef>());
        created.Plan = await _subscriptionService.GetSummaryAsync(company.CompanyId, isOwner: true);
        return created;
    }

    public async Task<CompanyInfo> GetAsync(long companyId, long userId)
    {
        var access = await _accessPolicy.RequireMemberAsync(companyId, userId);
        return await BuildInfoAsync(companyId, access);
    }

    public async Task<CompanyInfo> UpdateAsync(long companyId, long userId, CompanyUpdateInfo info)
    {
        // Acesso antes da validação: quem não é membro recebe 404 sem saber se o corpo era válido.
        var access = await _accessPolicy.RequireOwnerAsync(companyId, userId);
        await _updateValidator.EnsureValidAsync(info);

        var company = await _companyRepository.GetByIdAsync(companyId)
            ?? throw new NotFoundException(AccessContext.COMPANY_NOT_FOUND_MESSAGE);
        company.Name = info.Name.Trim();
        company.Document = NormalizeDocument(info.Document);
        company.TimeZone = info.TimeZone;
        company.ManualRetroDays = info.ManualRetroDays;
        company.UpdatedAt = _clock.UtcNow;
        await _companyRepository.UpdateAsync(company);

        return await BuildInfoAsync(companyId, access);
    }

    public async Task<CompanyInfo> TransferOwnershipAsync(long companyId, long userId, TransferOwnershipInfo info)
    {
        var access = await _accessPolicy.RequireOwnerAsync(companyId, userId);
        await _transferValidator.EnsureValidAsync(info);

        var company = await _companyRepository.GetByIdAsync(companyId)
            ?? throw new NotFoundException(AccessContext.COMPANY_NOT_FOUND_MESSAGE);
        var target = await _memberRepository.GetByIdAsync(companyId, info.MemberId!.Value)
            ?? throw new NotFoundException(MemberService.MEMBER_NOT_FOUND_MESSAGE);
        if (!target.IsActive)
            throw new BusinessRuleException(TRANSFER_INACTIVE_TARGET_MESSAGE);

        // Transferir para si mesmo não muda nada.
        if (target.UserId == company.OwnerUserId)
            return await BuildInfoAsync(companyId, access);

        var previousOwnerUserId = company.OwnerUserId;
        var now = _clock.UtcNow;
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            // Vínculos de equipe do novo e do antigo responsável não mudam (data-model › Invariantes): o responsável
            // já enxerga tudo e o antigo mantém as suas gerências.
            company.OwnerUserId = target.UserId;
            company.UpdatedAt = now;
            await _companyRepository.UpdateAsync(company);

            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }

        _logger.LogInformation(
            "Responsabilidade da empresa {CompanyId} transferida do usuário {PreviousOwnerUserId} para o membro {MemberId} (usuário {NewOwnerUserId}).",
            companyId, previousOwnerUserId, target.MemberId, target.UserId);

        // O chamador deixou de ser o responsável: o myAccess da resposta reflete isso.
        return await BuildInfoAsync(companyId, await _accessPolicy.GetContextAsync(companyId, userId));
    }

    public async Task DismissTeamsMigrationNoticeAsync(long companyId, long userId)
    {
        await _accessPolicy.RequireOwnerAsync(companyId, userId);
        var company = await _companyRepository.GetByIdAsync(companyId)
            ?? throw new NotFoundException(AccessContext.COMPANY_NOT_FOUND_MESSAGE);
        if (!company.TeamsMigrationNotice)
            return;

        company.TeamsMigrationNotice = false;
        company.UpdatedAt = _clock.UtcNow;
        await _companyRepository.UpdateAsync(company);
        _logger.LogInformation("Aviso de migração para equipes dispensado na empresa {CompanyId} pelo usuário {UserId}.", companyId, userId);
    }

    private async Task<CompanyInfo> BuildInfoAsync(long companyId, AccessContext access)
    {
        var company = await _companyRepository.GetByIdAsync(companyId)
            ?? throw new NotFoundException(AccessContext.COMPANY_NOT_FOUND_MESSAGE);
        var owner = await _memberRepository.GetByCompanyAndUserAsync(companyId, company.OwnerUserId);
        var ownerUser = owner?.User ?? await _userRepository.GetByIdAsync(company.OwnerUserId);
        var managedTeams = access.ManagedTeamIds.Count == 0
            ? new List<TeamRef>()
            : (await _teamRepository.ListByIdsAsync(access.ManagedTeamIds))
                .Select(t => new TeamRef { TeamId = t.TeamId, Name = t.Name })
                .OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(t => t.TeamId)
                .ToList();
        var info = ToInfo(company, owner?.MemberId ?? 0, ownerUser, access, managedTeams);
        // Resumo do plano para todos os membros (R-10); aplica a virada de período pendente (R-03). A cobrança pendente
        // da contratação/troca só vai para o responsável (006).
        info.Plan = await _subscriptionService.GetSummaryAsync(companyId, access.IsOwner);
        return info;
    }

    private static CompanyInfo ToInfo(
        Company company,
        long ownerMemberId,
        User? ownerUser,
        AccessContext access,
        List<TeamRef> managedTeams) => new()
    {
        CompanyId = company.CompanyId,
        Name = company.Name,
        Document = company.Document,
        TimeZone = company.TimeZone,
        ManualRetroDays = company.ManualRetroDays,
        Owner = new CompanyOwnerInfo
        {
            MemberId = ownerMemberId,
            UserId = company.OwnerUserId,
            Name = ownerUser?.Name ?? string.Empty
        },
        MyAccess = new MyAccessInfo
        {
            MemberId = access.MemberId ?? 0,
            IsOwner = access.IsOwner,
            ManagedTeams = managedTeams,
            TeamIds = access.TeamIds.OrderBy(id => id).ToList(),
            RecordsPunchesToday = access.RecordsPunchesToday,
            // O aviso é só para o responsável (R-05).
            TeamsMigrationNotice = access.IsOwner && company.TeamsMigrationNotice
        },
        CreatedAt = company.CreatedAt
    };

    private static string? NormalizeDocument(string? document) =>
        string.IsNullOrWhiteSpace(document) ? null : document.Trim();
}
