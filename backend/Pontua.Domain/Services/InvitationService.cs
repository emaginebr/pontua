using System.Security.Cryptography;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Validators;
using Pontua.DTO.Common;
using Pontua.DTO.Companies;
using Pontua.DTO.Invitations;
using Pontua.DTO.Positions;
using Pontua.DTO.Settings;
using Pontua.DTO.Teams;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>
/// Convites (R-13): token aleatório de 32 bytes em base64url, gravado em claro (o link pode ser recopiado),
/// reutilizável até expirar, ser revogado ou esgotar as vagas (<c>max_uses</c>, R-05 da 004). Convites com equipe (R-07 da 003): o responsável cria com ou sem equipe;
/// o gerente só com uma equipe que gerencia e só vê/revoga os convites das suas equipes. O aceite inclui o membro na
/// equipe do convite (se ela não estiver excluída), e o convite continua válido se o autor perder a gerência.
/// </summary>
public class InvitationService : IInvitationService
{
    public const int TOKEN_BYTES = 32;
    public const string INVITATION_NOT_FOUND_MESSAGE = "Convite não encontrado.";
    public const string ALREADY_MEMBER_MESSAGE = "Você já é membro ativo desta empresa.";

    /// <summary>Aceite concorrente do mesmo usuário: o índice único <c>(company_id, user_id)</c> recusou a gravação.</summary>
    public const string CONCURRENT_MEMBER_MESSAGE = "Você já é membro desta empresa.";
    public const string EXPIRED_MESSAGE = "Este convite expirou. Peça um novo link ao responsável pela empresa.";
    public const string REVOKED_MESSAGE = "Este convite foi revogado. Peça um novo link ao responsável pela empresa.";
    public const string INVITE_PATH = "/convite/";
    public const string FORBIDDEN_MESSAGE = "Somente o responsável ou um gerente de equipe pode gerenciar convites.";
    public const string TEAM_REQUIRED_MESSAGE = "Informe a equipe do convite.";
    public const string NOT_TEAM_INVITATION_MESSAGE = "Este convite não é de uma equipe que você gerencia.";

    private readonly IInvitationRepository<Invitation> _invitationRepository;
    private readonly ICompanyRepository<Company> _companyRepository;
    private readonly IPositionRepository<Position> _positionRepository;
    private readonly IMemberRepository<Member, MemberPosition> _memberRepository;
    private readonly ITeamRepository<Team, TeamMember, TeamManager> _teamRepository;
    private readonly IUserRepository<User> _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICompanyAccessPolicy _accessPolicy;
    private readonly IPlanLimitGuard _planLimitGuard;
    private readonly ICompanyClock _companyClock;
    private readonly IClock _clock;
    private readonly IValidator<InvitationInsertInfo> _insertValidator;
    private readonly AppSettings _appSettings;
    private readonly ILogger<InvitationService> _logger;

    private readonly ISubscriptionService _subscriptionService;

    public InvitationService(
        IInvitationRepository<Invitation> invitationRepository,
        ICompanyRepository<Company> companyRepository,
        IPositionRepository<Position> positionRepository,
        IMemberRepository<Member, MemberPosition> memberRepository,
        ITeamRepository<Team, TeamMember, TeamManager> teamRepository,
        IUserRepository<User> userRepository,
        IUnitOfWork unitOfWork,
        ICompanyAccessPolicy accessPolicy,
        IPlanLimitGuard planLimitGuard,
        ICompanyClock companyClock,
        IClock clock,
        IValidator<InvitationInsertInfo> insertValidator,
        IOptions<AppSettings> appSettings,
        ISubscriptionService subscriptionService,
        ILogger<InvitationService> logger)
    {
        _subscriptionService = subscriptionService;
        _invitationRepository = invitationRepository;
        _companyRepository = companyRepository;
        _positionRepository = positionRepository;
        _memberRepository = memberRepository;
        _teamRepository = teamRepository;
        _userRepository = userRepository;
        _unitOfWork = unitOfWork;
        _accessPolicy = accessPolicy;
        _planLimitGuard = planLimitGuard;
        _companyClock = companyClock;
        _clock = clock;
        _insertValidator = insertValidator;
        _appSettings = appSettings.Value;
        _logger = logger;
    }

    public async Task<List<InvitationInfo>> ListAsync(
        long companyId, long userId, DateRangeQuery? query, string? status, long? teamId = null)
    {
        var access = await RequireInvitationManagerAsync(companyId, userId);
        var statusFilter = ParseStatusFilter(status);
        if (teamId != null && !access.IsOwner && !access.ManagedTeamIds.Contains(teamId.Value))
            throw new ForbiddenException(CompanyAccessPolicy.NOT_TEAM_MANAGER_MESSAGE);

        var company = await RequireCompanyAsync(companyId);
        var range = DateRangeResolver.Resolve(query, _companyClock.TodayLocal(company.TimeZone));
        var (fromUtc, toUtc) = _companyClock.UtcBounds(range.Start, range.End, company.TimeZone);

        var invitations = (await _invitationRepository.ListByCompanyAsync(companyId, fromUtc, toUtc))
            .Where(i => access.IsOwner || (i.TeamId != null && access.ManagedTeamIds.Contains(i.TeamId.Value)))
            .Where(i => teamId == null || i.TeamId == teamId)
            .ToList();
        var now = _clock.UtcNow;
        if (statusFilter != null)
            invitations = invitations.Where(i => StatusOf(i, now) == statusFilter).ToList();
        if (invitations.Count == 0)
            return new List<InvitationInfo>();

        var positions = (await _positionRepository.ListByCompanyAsync(companyId)).ToDictionary(p => p.PositionId);
        var creators = (await _userRepository.GetByIdsAsync(invitations.Select(i => i.CreatedByUserId)))
            .ToDictionary(u => u.UserId, u => u.Name);
        var teamIds = invitations.Where(i => i.TeamId != null).Select(i => i.TeamId!.Value).Distinct().ToList();
        var teams = teamIds.Count == 0
            ? new Dictionary<long, Team>()
            : (await _teamRepository.ListByIdsAsync(teamIds)).ToDictionary(t => t.TeamId);

        return invitations
            .OrderByDescending(i => i.CreatedAt).ThenByDescending(i => i.InvitationId)
            .Select(i => ToInfo(
                i,
                positions.GetValueOrDefault(i.PositionId),
                i.TeamId == null ? null : teams.GetValueOrDefault(i.TeamId.Value),
                creators.GetValueOrDefault(i.CreatedByUserId),
                now))
            .ToList();
    }

    public async Task<InvitationInfo> CreateAsync(long companyId, long userId, InvitationInsertInfo info)
    {
        var access = await RequireInvitationManagerAsync(companyId, userId);
        await _insertValidator.EnsureValidAsync(info);

        // Gerente: equipe obrigatória e gerenciada por ele (R-07); responsável: equipe opcional, mas existente.
        if (!access.IsOwner && info.TeamId == null)
            throw new Exceptions.ValidationException("teamId", TEAM_REQUIRED_MESSAGE);
        var team = info.TeamId == null ? null : await _accessPolicy.RequireManagesTeamAsync(access, info.TeamId.Value);

        var position = await _positionRepository.GetByIdAsync(companyId, info.PositionId!.Value)
            ?? throw new NotFoundException(PositionService.POSITION_NOT_FOUND_MESSAGE);
        // Cargo arquivado não entra em convites novos (004 › R-11).
        PositionService.EnsureNotArchived(position);

        var now = _clock.UtcNow;
        var maxUses = info.MaxUses ?? InvitationInsertInfo.DEFAULT_MAX_USES;
        Invitation invitation;
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            // As vagas do convite ficam reservadas no limite de colaboradores do plano (FR-008, R-05 da 004).
            await _planLimitGuard.EnsureCanAddMembersAsync(companyId, maxUses);

            invitation = await _invitationRepository.InsertAsync(new Invitation
            {
                CompanyId = companyId,
                PositionId = position.PositionId,
                TeamId = team?.TeamId,
                Token = GenerateToken(),
                ExpiresAt = now.AddDays(info.ExpiresInDays ?? InvitationInsertInfo.DEFAULT_EXPIRES_IN_DAYS),
                RevokedAt = null,
                AcceptedCount = 0,
                MaxUses = maxUses,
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

        var creator = await _userRepository.GetByIdAsync(userId);
        _logger.LogInformation("Convite {InvitationId} para o cargo {PositionId} e a equipe {TeamId} criado na empresa {CompanyId} pelo usuário {UserId}.",
            invitation.InvitationId, position.PositionId, team?.TeamId, companyId, userId);
        return ToInfo(invitation, position, team, creator?.Name, now);
    }

    public async Task RevokeAsync(long companyId, long userId, long invitationId)
    {
        var access = await RequireInvitationManagerAsync(companyId, userId);
        var invitation = await _invitationRepository.GetByIdAsync(companyId, invitationId)
            ?? throw new NotFoundException(INVITATION_NOT_FOUND_MESSAGE);
        if (!access.IsOwner && (invitation.TeamId == null || !access.ManagedTeamIds.Contains(invitation.TeamId.Value)))
            throw new ForbiddenException(NOT_TEAM_INVITATION_MESSAGE);

        if (invitation.RevokedAt != null)
            return;

        invitation.RevokedAt = _clock.UtcNow;
        await _invitationRepository.UpdateAsync(invitation);
        _logger.LogInformation("Convite {InvitationId} revogado na empresa {CompanyId} pelo usuário {UserId}.",
            invitationId, companyId, userId);
    }

    public async Task<InvitationPublicInfo> GetPublicAsync(string token)
    {
        var invitation = await RequireByTokenAsync(token);
        var company = await RequireCompanyAsync(invitation.CompanyId);
        var position = await _positionRepository.GetByIdAsync(invitation.CompanyId, invitation.PositionId);
        var team = invitation.TeamId == null ? null : await _teamRepository.GetByIdAsync(invitation.CompanyId, invitation.TeamId.Value);

        return new InvitationPublicInfo
        {
            CompanyName = company.Name,
            PositionName = position?.Name ?? string.Empty,
            TeamName = team?.Name,
            Status = StatusOf(invitation, _clock.UtcNow),
            ExpiresAt = invitation.ExpiresAt
        };
    }

    public async Task<CompanySummary> AcceptAsync(string token, long userId)
    {
        var invitation = await RequireByTokenAsync(token);
        var now = _clock.UtcNow;

        // Revogado tem prioridade: é a informação mais útil para quem recebeu o link.
        switch (StatusOf(invitation, now))
        {
            case InvitationStatuses.REVOKED:
                throw new BusinessRuleException(REVOKED_MESSAGE);
            case InvitationStatuses.EXPIRED:
                throw new BusinessRuleException(EXPIRED_MESSAGE);
        }

        var company = await RequireCompanyAsync(invitation.CompanyId);
        var position = await _positionRepository.GetByIdAsync(company.CompanyId, invitation.PositionId)
            ?? throw new NotFoundException(PositionService.POSITION_NOT_FOUND_MESSAGE);

        var member = await _memberRepository.GetByCompanyAndUserAsync(company.CompanyId, userId);
        if (member is { IsActive: true })
            throw new ConflictException(ALREADY_MEMBER_MESSAGE);

        // Esgotado (R-05 da 004) depois do "já é membro": quem já entrou continua recebendo 409. O guard confere de novo
        // sob a trava, para os aceites concorrentes.
        if (invitation.IsExhausted)
            throw new BusinessRuleException(PlanLimitGuard.INVITATION_USED_MESSAGE);

        // 005 (R-06): o aceite é rota fora de companies/{id} (o filtro não pega): a empresa bloqueada recusa aqui.
        if (await _subscriptionService.GetBlockedAtAsync(company.CompanyId) != null)
            throw new CompanyBlockedException(isOwner: false);

        var today = _companyClock.TodayLocal(company.TimeZone);
        var reactivated = member != null;

        // Equipe do convite, se ainda não excluída (R-07). O autor pode ter perdido a gerência: o convite vale.
        var team = invitation.TeamId == null ? null : await _teamRepository.GetByIdAsync(company.CompanyId, invitation.TeamId.Value);

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            // Trava a assinatura e confere, sob a trava, se o convite ainda tem vaga e se a empresa cabe no plano
            // (FR-008/FR-010, R-04 da 004): aceites simultâneos pela última vaga → só um entra.
            await _planLimitGuard.EnsureCanAcceptAsync(company.CompanyId, invitation);

            if (member == null)
            {
                member = await _memberRepository.InsertAsync(new Member
                {
                    CompanyId = company.CompanyId,
                    UserId = userId,
                    Status = MemberStatus.Active,
                    JoinedAt = now,
                    ActiveSince = today,
                    CreatedAt = now,
                    UpdatedAt = now
                });
            }
            else
            {
                // Membro desativado volta com o cargo do novo convite (edge case da spec).
                member.Status = MemberStatus.Active;
                member.DeactivatedAt = null;
                member.ActiveSince = today;
                member.UpdatedAt = now;
                member = await _memberRepository.UpdateAsync(member);
            }

            await _memberRepository.UpsertPositionAsync(new MemberPosition
            {
                MemberId = member.MemberId,
                PositionId = position.PositionId,
                EffectiveFrom = today,
                CreatedByUserId = userId,
                CreatedAt = now
            });

            // Membro novo ou reativado não tem vínculos ativos (a desativação os encerra, FR-010).
            if (team != null)
            {
                await _teamRepository.AddCollaboratorsAsync(new[]
                {
                    new TeamMember { TeamId = team.TeamId, MemberId = member.MemberId, AddedAt = now, AddedByUserId = userId }
                });
            }

            // Incremento atômico no banco: aceites simultâneos (de usuários diferentes) não perdem contagem.
            await _invitationRepository.IncrementAcceptedCountAsync(invitation.InvitationId);

            await _unitOfWork.CommitAsync();
        }
        catch (UniqueConstraintViolationException ex)
        {
            // Dois aceites simultâneos do mesmo usuário: o segundo esbarra no índice único de members
            // (company_id, user_id) ou de member_positions (member_id, effective_from).
            await _unitOfWork.RollbackAsync();
            _logger.LogInformation(
                "Aceite concorrente do convite {InvitationId} pelo usuário {UserId} na empresa {CompanyId} recusado ({Constraint}).",
                invitation.InvitationId, userId, company.CompanyId, ex.ConstraintName);
            throw new ConflictException(CONCURRENT_MEMBER_MESSAGE);
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }

        _logger.LogInformation(
            "Convite {InvitationId} aceito pelo usuário {UserId}: membro {MemberId} {Action} na empresa {CompanyId} com o cargo {PositionId} e a equipe {TeamId}.",
            invitation.InvitationId, userId, member.MemberId, reactivated ? "reativado" : "criado", company.CompanyId, position.PositionId, team?.TeamId);

        return new CompanySummary
        {
            CompanyId = company.CompanyId,
            Name = company.Name,
            IsOwner = company.OwnerUserId == userId,
            // Membro novo ou reativado: a desativação encerra as gerências (FR-010), então nunca gerencia equipes aqui.
            ManagesTeams = false,
            MemberId = member.MemberId,
            PositionName = position.Name
        };
    }

    /// <summary>32 bytes de <see cref="RandomNumberGenerator"/> em base64url sem padding (43 caracteres).</summary>
    public static string GenerateToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(TOKEN_BYTES);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>Situação derivada: revogado → expirado (<c>expires_at ≤ agora</c>) → esgotado (<c>used</c>) → ativo.</summary>
    public static string StatusOf(Invitation invitation, DateTime utcNow)
    {
        if (invitation.RevokedAt != null)
            return InvitationStatuses.REVOKED;
        if (invitation.ExpiresAt <= utcNow)
            return InvitationStatuses.EXPIRED;
        return invitation.IsExhausted ? InvitationStatuses.USED : InvitationStatuses.ACTIVE;
    }

    public string BuildUrl(string token) => $"{_appSettings.FrontendBaseUrl.TrimEnd('/')}{INVITE_PATH}{token}";

    private InvitationInfo ToInfo(Invitation invitation, Position? position, Team? team, string? createdBy, DateTime now) => new()
    {
        InvitationId = invitation.InvitationId,
        Position = new PositionRef { PositionId = invitation.PositionId, Name = position?.Name ?? string.Empty },
        Team = team == null ? null : new TeamRef { TeamId = team.TeamId, Name = team.Name },
        Token = invitation.Token,
        Url = BuildUrl(invitation.Token),
        Status = StatusOf(invitation, now),
        ExpiresAt = invitation.ExpiresAt,
        AcceptedCount = invitation.AcceptedCount,
        MaxUses = invitation.MaxUses,
        CreatedBy = createdBy ?? string.Empty,
        CreatedAt = invitation.CreatedAt
    };

    /// <summary>Responsável ou gerente de ao menos uma equipe (🧭); membro comum → 403; sem vínculo → 404.</summary>
    private async Task<AccessContext> RequireInvitationManagerAsync(long companyId, long userId)
    {
        var access = await _accessPolicy.RequireMemberAsync(companyId, userId);
        if (!access.CanSuperviseAnyone)
            throw new ForbiddenException(FORBIDDEN_MESSAGE);
        return access;
    }

    private static string? ParseStatusFilter(string? status)
    {
        if (string.IsNullOrWhiteSpace(status))
            return null;
        var normalized = status.Trim().ToLowerInvariant();
        if (!InvitationStatuses.ALL.Contains(normalized))
            throw new Exceptions.ValidationException("status", "Situação inválida. Use active, used, expired ou revoked.");
        return normalized;
    }

    private async Task<Invitation> RequireByTokenAsync(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
            throw new NotFoundException(INVITATION_NOT_FOUND_MESSAGE);
        return await _invitationRepository.GetByTokenAsync(token.Trim())
            ?? throw new NotFoundException(INVITATION_NOT_FOUND_MESSAGE);
    }

    private async Task<Company> RequireCompanyAsync(long companyId) =>
        await _companyRepository.GetByIdAsync(companyId)
        ?? throw new NotFoundException(AccessContext.COMPANY_NOT_FOUND_MESSAGE);
}
