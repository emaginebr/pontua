using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.Domain.Validators;
using Pontua.DTO.Auth;
using Pontua.DTO.Invitations;
using Pontua.DTO.Settings;
using Pontua.Infra.Interfaces.Repository;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Domain;

/// <summary>
/// T029 (US4, R-09): email opcional do convidado — validado e normalizado; com email → outbox <c>invitation</c>
/// (convidante, empresa, cargo, equipe, link, validade); sem email → nada; reenvio (<c>send-email</c>: sem email 409,
/// inativo 409, &lt; 60 s 429); aceite com email não validado (igual → valida, diferente → 403
/// <c>email_not_verified</c>); cadastro pelo convite; dica mascarada na consulta pública.
/// </summary>
public class InvitationEmailTests
{
    private static readonly DateTime NOW = new(2026, 11, 25, 15, 0, 0, DateTimeKind.Utc); // 12:00 em São Paulo
    private const long COMPANY = 3;
    private const long OWNER_USER = 7;
    private const long MANAGER_USER = 10;
    private const long NEW_USER = 20;
    private const long SUPORTE = 60;
    private const long VENDAS = 61;
    private const long ATENDENTE = 40;
    private const string BASE_URL = "https://pontua.site/";

    private readonly Mock<IInvitationRepository<Invitation>> _invitations = new();
    private readonly Mock<ICompanyRepository<Company>> _companies = new();
    private readonly Mock<IPositionRepository<Position>> _positions = new();
    private readonly Mock<IMemberRepository<Member, MemberPosition>> _members = new();
    private readonly Mock<IUserRepository<User>> _users = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<ICompanyAccessPolicy> _access = new();
    private readonly Mock<ISubscriptionService> _subscriptions = new();
    private readonly Mock<IEmailOutbox> _outbox = new();
    private readonly Mock<IAuthService> _auth = new();
    private readonly Mock<IClock> _clock = new();
    private readonly TeamStore _teams = new();

    private readonly List<Invitation> _store = new();
    private readonly List<User> _userStore = new();
    private readonly List<(EmailType Type, string To, IReadOnlyDictionary<string, string> Values, string? DedupeKey, bool InTransaction)> _enqueued = new();
    private bool _inTransaction;
    private DateTime _now = NOW;

    private readonly InvitationService _sut;

    public InvitationEmailTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(() => _now);
        _companies.Setup(r => r.GetByIdAsync(COMPANY)).ReturnsAsync(new Company
        {
            CompanyId = COMPANY, Name = "Padaria Sol", OwnerUserId = OWNER_USER, Document = "12345678000195",
            TimeZone = "America/Sao_Paulo"
        });
        _positions.Setup(r => r.GetByIdAsync(COMPANY, ATENDENTE))
            .ReturnsAsync(new Position { PositionId = ATENDENTE, CompanyId = COMPANY, Name = "Atendente" });
        _positions.Setup(r => r.ListByCompanyAsync(COMPANY))
            .ReturnsAsync(new List<Position> { new() { PositionId = ATENDENTE, CompanyId = COMPANY, Name = "Atendente" } });
        _userStore.Add(new User { UserId = OWNER_USER, Name = "Ana Silva", Email = "ana@padaria.com" });
        _userStore.Add(new User { UserId = MANAGER_USER, Name = "Carlos Lima", Email = "carlos@padaria.com" });
        _users.Setup(r => r.GetByIdAsync(It.IsAny<long>())).ReturnsAsync((long id) => _userStore.FirstOrDefault(u => u.UserId == id));
        _users.Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((IEnumerable<long> ids) => _userStore.Where(u => ids.Contains(u.UserId)).ToList());
        _users.Setup(r => r.UpdateAsync(It.IsAny<User>())).ReturnsAsync((User u) => u);

        var owner = new AccessContext { CompanyId = COMPANY, UserId = OWNER_USER, MemberId = 12, IsActive = true, IsOwner = true };
        var manager = new AccessContext
        {
            CompanyId = COMPANY, UserId = MANAGER_USER, MemberId = 16, IsActive = true, ManagedTeamIds = new[] { SUPORTE }
        };
        _access.Setup(a => a.RequireMemberAsync(COMPANY, OWNER_USER)).ReturnsAsync(owner);
        _access.Setup(a => a.RequireMemberAsync(COMPANY, MANAGER_USER)).ReturnsAsync(manager);
        _access.Setup(a => a.RequireManagesTeamAsync(It.IsAny<AccessContext>(), It.IsAny<long>()))
            .ReturnsAsync((AccessContext context, long teamId) =>
            {
                var team = _teams.Teams.First(t => t.TeamId == teamId);
                if (!context.IsOwner && !context.ManagedTeamIds.Contains(teamId))
                    throw new ForbiddenException(CompanyAccessPolicy.NOT_TEAM_MANAGER_MESSAGE);
                return team;
            });
        _teams.AddTeam(SUPORTE, COMPANY, "Suporte");
        _teams.AddTeam(VENDAS, COMPANY, "Vendas");

        _unitOfWork.Setup(u => u.BeginTransactionAsync()).Callback(() => _inTransaction = true).Returns(Task.CompletedTask);
        _unitOfWork.Setup(u => u.CommitAsync()).Callback(() => _inTransaction = false).Returns(Task.CompletedTask);
        _unitOfWork.Setup(u => u.RollbackAsync()).Callback(() => _inTransaction = false).Returns(Task.CompletedTask);

        _invitations.Setup(r => r.InsertAsync(It.IsAny<Invitation>())).ReturnsAsync((Invitation i) =>
        {
            i.InvitationId = _store.Count + 1;
            _store.Add(i);
            return i;
        });
        _invitations.Setup(r => r.UpdateAsync(It.IsAny<Invitation>())).ReturnsAsync((Invitation i) => i);
        _invitations.Setup(r => r.GetByTokenAsync(It.IsAny<string>()))
            .ReturnsAsync((string token) => _store.FirstOrDefault(i => i.Token == token));
        _invitations.Setup(r => r.GetByIdAsync(COMPANY, It.IsAny<long>()))
            .ReturnsAsync((long _, long id) => _store.FirstOrDefault(i => i.InvitationId == id));
        _invitations.Setup(r => r.IncrementAcceptedCountAsync(It.IsAny<long>())).Returns((long id) =>
        {
            _store.Single(i => i.InvitationId == id).AcceptedCount++;
            return Task.CompletedTask;
        });

        _members.Setup(r => r.InsertAsync(It.IsAny<Member>())).ReturnsAsync((Member m) =>
        {
            m.MemberId = 100;
            return m;
        });
        _members.Setup(r => r.UpsertPositionAsync(It.IsAny<MemberPosition>())).ReturnsAsync((MemberPosition mp) => mp);

        _outbox.Setup(o => o.EnqueueAsync(It.IsAny<EmailType>(), It.IsAny<string>(), It.IsAny<string?>(),
                It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<string?>(), It.IsAny<long?>(), It.IsAny<long?>()))
            .ReturnsAsync((EmailType type, string to, string? _, IReadOnlyDictionary<string, string> values, string? dedupe,
                long? _, long? _) =>
            {
                if (dedupe != null && _enqueued.Any(e => e.DedupeKey == dedupe))
                    return false;
                _enqueued.Add((type, to, values, dedupe, _inTransaction));
                return true;
            });

        _sut = new InvitationService(
            _invitations.Object, _companies.Object, _positions.Object, _members.Object, _teams.Object, _users.Object,
            _unitOfWork.Object, _access.Object, new Mock<IPlanLimitGuard>().Object, new CompanyClock(_clock.Object),
            _clock.Object, new InvitationInsertInfoValidator(), Options.Create(new AppSettings { FrontendBaseUrl = BASE_URL }),
            _subscriptions.Object, _outbox.Object, _auth.Object, NullLogger<InvitationService>.Instance);

        // Token novo emitido para o usuário no estado depois do aceite (email validado → sem a restrição).
        _auth.Setup(a => a.IssueTokenAsync(It.IsAny<long>())).ReturnsAsync((long id) =>
        {
            var user = _userStore.Single(u => u.UserId == id);
            return new AuthResult { Token = "jwt-novo", User = AuthService.ToInfo(user) };
        });
    }

    private static InvitationInsertInfo Insert(string? email, long? teamId = SUPORTE) =>
        new() { PositionId = ATENDENTE, TeamId = teamId, InviteeEmail = email };

    private Invitation AddInvitation(string? inviteeEmail = "bia@ex.com", DateTime? emailSentAt = null, DateTime? revokedAt = null,
        DateTime? expiresAt = null, int accepted = 0, long? teamId = SUPORTE)
    {
        var invitation = new Invitation
        {
            InvitationId = _store.Count + 1,
            CompanyId = COMPANY,
            PositionId = ATENDENTE,
            TeamId = teamId,
            Token = InvitationService.GenerateToken(),
            ExpiresAt = expiresAt ?? NOW.AddDays(7),
            RevokedAt = revokedAt,
            AcceptedCount = accepted,
            MaxUses = 1,
            InviteeEmail = inviteeEmail,
            EmailSentAt = emailSentAt,
            CreatedByUserId = OWNER_USER,
            CreatedAt = NOW.AddDays(-1)
        };
        _store.Add(invitation);
        return invitation;
    }

    private User AddUser(string email, bool pending)
    {
        var user = new User
        {
            UserId = NEW_USER, Name = "Bia Rocha", Email = email, EmailVerificationRequired = pending,
            OnboardingCompletedAt = NOW
        };
        _userStore.Add(user);
        return user;
    }

    // ---------- Criação ----------

    [Theory]
    [InlineData("nao-e-email")]
    [InlineData("bia@")]
    public async Task Create_WithInvalidEmail_ShouldReturn400OnInviteeEmail(string email)
    {
        var act = () => _sut.CreateAsync(COMPANY, OWNER_USER, Insert(email));

        var ex = (await act.Should().ThrowAsync<ValidationException>()).Which;
        ex.Errors.Should().ContainSingle(e => e.Field == "inviteeEmail");
        _store.Should().BeEmpty();
        _enqueued.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_WithTooLongEmail_ShouldReturn400()
    {
        var act = () => _sut.CreateAsync(COMPANY, OWNER_USER, Insert(new string('a', 250) + "@ex.com"));

        (await act.Should().ThrowAsync<ValidationException>()).Which.Errors.Should().Contain(e => e.Field == "inviteeEmail");
    }

    [Fact]
    public async Task Create_WithEmail_ShouldNormalize_AndEnqueueTheInvitation_InTheTransaction()
    {
        var info = await _sut.CreateAsync(COMPANY, OWNER_USER, Insert("  Bia@Ex.COM "));

        var invitation = _store.Single();
        invitation.InviteeEmail.Should().Be("bia@ex.com");
        invitation.EmailSentAt.Should().Be(NOW);
        info.InviteeEmail.Should().Be("bia@ex.com");
        info.EmailSentAt.Should().Be(NOW);

        var email = _enqueued.Should().ContainSingle().Which;
        email.Type.Should().Be(EmailType.Invitation);
        email.To.Should().Be("bia@ex.com");
        email.DedupeKey.Should().Be($"invitation:{invitation.InvitationId}");
        email.InTransaction.Should().BeTrue();
        email.Values.Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["inviterName"] = "Ana Silva",
            ["companyName"] = "Padaria Sol",
            ["positionName"] = "Atendente",
            ["teamName"] = "Suporte",
            ["inviteUrl"] = "https://pontua.site/convite/" + invitation.Token,
            ["expiresAt"] = "02/12/2026"
        });
        email.Values.Values.Should().NotContain(v => v.Contains("12345678000195"), "nenhum CPF/CNPJ no payload (FR-029)");
    }

    [Fact]
    public async Task Create_ByManager_WithoutTeamName_WhenOwnerInvitesWithoutTeam()
    {
        await _sut.CreateAsync(COMPANY, MANAGER_USER, Insert("bia@ex.com"));
        await _sut.CreateAsync(COMPANY, OWNER_USER, Insert("caio@ex.com", teamId: null));

        _enqueued[0].Values["inviterName"].Should().Be("Carlos Lima");
        _enqueued[1].Values.Should().NotContainKey("teamName", "equipe é opcional no template");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Create_WithoutEmail_ShouldNotSendAnything(string? email)
    {
        var info = await _sut.CreateAsync(COMPANY, OWNER_USER, Insert(email));

        _store.Single().InviteeEmail.Should().BeNull();
        info.EmailSentAt.Should().BeNull();
        _enqueued.Should().BeEmpty();
    }

    // ---------- Reenvio ----------

    [Fact]
    public async Task SendEmail_ShouldEnqueueAgain_AndUpdateEmailSentAt()
    {
        var invitation = AddInvitation(emailSentAt: NOW.AddMinutes(-1));

        var info = await _sut.SendEmailAsync(COMPANY, OWNER_USER, invitation.InvitationId);

        info.EmailSentAt.Should().Be(NOW);
        invitation.EmailSentAt.Should().Be(NOW);
        var email = _enqueued.Should().ContainSingle().Which;
        email.Type.Should().Be(EmailType.Invitation);
        email.To.Should().Be("bia@ex.com");
        email.InTransaction.Should().BeTrue();
        email.Values["inviterName"].Should().Be("Ana Silva", "quem convidou é quem criou o convite");
    }

    [Fact]
    public async Task SendEmail_Twice_ShouldEnqueueTwoMessages()
    {
        var invitation = AddInvitation(emailSentAt: NOW.AddMinutes(-5));

        await _sut.SendEmailAsync(COMPANY, OWNER_USER, invitation.InvitationId);
        _now = NOW.AddSeconds(61);
        await _sut.SendEmailAsync(COMPANY, OWNER_USER, invitation.InvitationId);

        _enqueued.Should().HaveCount(2);
        _enqueued.Select(e => e.DedupeKey).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task SendEmail_WithoutEmail_ShouldReturn409()
    {
        var invitation = AddInvitation(inviteeEmail: null);

        var act = () => _sut.SendEmailAsync(COMPANY, OWNER_USER, invitation.InvitationId);

        (await act.Should().ThrowAsync<CodedConflictException>()).Which.Code.Should().Be("invitation_without_email");
        _enqueued.Should().BeEmpty();
    }

    [Theory]
    [InlineData("revoked")]
    [InlineData("expired")]
    [InlineData("used")]
    public async Task SendEmail_OfInactiveInvitation_ShouldReturn409(string status)
    {
        var invitation = status switch
        {
            "revoked" => AddInvitation(revokedAt: NOW.AddHours(-1)),
            "expired" => AddInvitation(expiresAt: NOW.AddHours(-1)),
            _ => AddInvitation(accepted: 1)
        };

        var act = () => _sut.SendEmailAsync(COMPANY, OWNER_USER, invitation.InvitationId);

        (await act.Should().ThrowAsync<CodedConflictException>()).Which.Code.Should().Be("invitation_not_active");
        _enqueued.Should().BeEmpty();
    }

    [Fact]
    public async Task SendEmail_LessThan60SecondsAfterTheLast_ShouldReturn429WithRetryAfter()
    {
        var invitation = AddInvitation(emailSentAt: NOW.AddSeconds(-45));

        var act = () => _sut.SendEmailAsync(COMPANY, OWNER_USER, invitation.InvitationId);

        var ex = (await act.Should().ThrowAsync<TooManyRequestsException>()).Which;
        ex.Code.Should().Be("invitation_email_too_soon");
        ex.RetryAfterSeconds.Should().Be(15);
        invitation.EmailSentAt.Should().Be(NOW.AddSeconds(-45));
        _enqueued.Should().BeEmpty();
    }

    [Fact]
    public async Task SendEmail_ByManager_OfAnotherTeam_ShouldReturn403()
    {
        var invitation = AddInvitation(teamId: VENDAS);

        var act = () => _sut.SendEmailAsync(COMPANY, MANAGER_USER, invitation.InvitationId);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task SendEmail_UnknownInvitation_ShouldReturn404()
    {
        var act = () => _sut.SendEmailAsync(COMPANY, OWNER_USER, 999);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    // ---------- Consulta pública ----------

    [Fact]
    public async Task GetPublic_ShouldReturnAMaskedHint_NeverTheFullEmail()
    {
        var withEmail = AddInvitation(inviteeEmail: "bia@ex.com");
        var withoutEmail = AddInvitation(inviteeEmail: null);

        (await _sut.GetPublicAsync(withEmail.Token)).InviteeEmailHint.Should().Be("b***@ex.com");
        (await _sut.GetPublicAsync(withoutEmail.Token)).InviteeEmailHint.Should().BeNull();
    }

    // ---------- Aceite ----------

    [Fact]
    public async Task Accept_PendingAccount_WithAnotherEmail_ShouldReturn403EmailNotVerified()
    {
        var invitation = AddInvitation(inviteeEmail: "bia@ex.com");
        AddUser("outra@ex.com", pending: true);

        var act = () => _sut.AcceptAsync(invitation.Token, NEW_USER);

        (await act.Should().ThrowAsync<EmailNotVerifiedException>()).Which.Code.Should().Be("email_not_verified");
        invitation.AcceptedCount.Should().Be(0);
    }

    [Fact]
    public async Task Accept_PendingAccount_OfInvitationWithoutEmail_ShouldReturn403()
    {
        var invitation = AddInvitation(inviteeEmail: null);
        AddUser("bia@ex.com", pending: true);

        var act = () => _sut.AcceptAsync(invitation.Token, NEW_USER);

        await act.Should().ThrowAsync<EmailNotVerifiedException>();
    }

    [Fact]
    public async Task Accept_PendingAccount_WithTheSameEmail_ShouldVerify_AndSendTheWelcomeOnce()
    {
        var invitation = AddInvitation(inviteeEmail: "bia@ex.com");
        var user = AddUser("bia@ex.com", pending: true);

        var summary = await _sut.AcceptAsync(invitation.Token, NEW_USER);

        summary.CompanyId.Should().Be(COMPANY);
        summary.Auth.Should().NotBeNull("o token atual ainda tem email_verified=false");
        summary.Auth!.Token.Should().Be("jwt-novo");
        summary.Auth.User.EmailVerified.Should().BeTrue();
        _auth.Verify(a => a.IssueTokenAsync(NEW_USER), Times.Once);
        user.EmailVerifiedAt.Should().Be(NOW);
        user.IsEmailVerificationPending.Should().BeFalse();
        user.WelcomeEmailSentAt.Should().Be(NOW);
        var welcome = _enqueued.Should().ContainSingle().Which;
        welcome.Type.Should().Be(EmailType.AccountCreated);
        welcome.DedupeKey.Should().Be($"account-created:{NEW_USER}");
        welcome.InTransaction.Should().BeTrue();
    }

    [Fact]
    public async Task Accept_VerifiedAccount_WithAnotherEmail_ShouldWorkAsBefore()
    {
        var invitation = AddInvitation(inviteeEmail: "bia@ex.com");
        AddUser("outra@ex.com", pending: false);

        var result = await _sut.AcceptAsync(invitation.Token, NEW_USER);

        invitation.AcceptedCount.Should().Be(1);
        result.Auth.Should().BeNull("o aceite não validou email nenhum");
        _auth.Verify(a => a.IssueTokenAsync(It.IsAny<long>()), Times.Never);
        _enqueued.Should().BeEmpty();
    }

    [Fact]
    public void AcceptResult_ShouldOmitAuth_WhenNull_AndKeepTheCompanyFields()
    {
        var withoutAuth = System.Text.Json.JsonSerializer.Serialize(new InvitationAcceptResult { CompanyId = COMPANY, Name = "Padaria Sol" });
        var withAuth = System.Text.Json.JsonSerializer.Serialize(new InvitationAcceptResult
        {
            CompanyId = COMPANY, Auth = new AuthResult { Token = "jwt" }
        });

        withoutAuth.Should().Contain("\"companyId\":3").And.Contain("\"memberId\"").And.NotContain("\"auth\"");
        withAuth.Should().Contain("\"auth\":{\"token\":\"jwt\"");
    }

    [Fact]
    public async Task IssueToken_AfterTheEmailWasVerified_ShouldNotCarryTheRestriction()
    {
        var ctx = new AuthTestContext();
        var user = ctx.AddUser("bia@ex.com");
        user.EmailVerificationRequired = true;
        user.EmailVerifiedAt = ctx.Now;

        var result = await ctx.AuthService().IssueTokenAsync(user.UserId);

        result.IsNewUser.Should().BeFalse();
        result.User.EmailVerified.Should().BeTrue();
        new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().ReadJwtToken(result.Token).Claims
            .Single(c => c.Type == TokenService.CLAIM_EMAIL_VERIFIED).Value.Should().BeEquivalentTo("true");
        await FluentActions.Awaiting(() => ctx.AuthService().IssueTokenAsync(999)).Should().ThrowAsync<UnauthorizedException>();
    }

    // ---------- Cadastro pelo convite (AuthService, R-09) ----------

    [Fact]
    public async Task RegisterByInvitation_SameEmail_ShouldBeVerifiedWithoutWizard_DifferentEmail_ShouldRequireTheCode()
    {
        var ctx = new AuthTestContext();
        ctx.Invitations.Add(new Invitation { InvitationId = 1, CompanyId = COMPANY, Token = "tok-1", InviteeEmail = "bia@ex.com", ExpiresAt = ctx.Now.AddDays(7), MaxUses = 1 });
        ctx.Invitations.Add(new Invitation { InvitationId = 2, CompanyId = COMPANY, Token = "tok-2", InviteeEmail = "bia@ex.com", ExpiresAt = ctx.Now.AddDays(7), MaxUses = 1 });

        var same = await ctx.AuthService().RegisterAsync(Register("bia@ex.com", "tok-1"));
        var other = await ctx.AuthService().RegisterAsync(Register("caio@ex.com", "tok-2"));

        same.User.EmailVerified.Should().BeTrue();
        same.User.Onboarding.Pending.Should().BeFalse();
        same.User.Onboarding.Step.Should().Be(OnboardingSteps.DONE);
        other.User.EmailVerified.Should().BeFalse();
        other.User.Onboarding.Pending.Should().BeFalse("cadastro por convite não passa pelos passos de empresa/plano");
        other.User.Onboarding.Step.Should().Be(OnboardingSteps.VERIFY);
        ctx.SentNow.Should().ContainSingle(s => s.Type == EmailType.VerificationCode && s.To == "caio@ex.com");
    }

    private static RegisterInfo Register(string email, string token) => new()
    {
        Name = "Bia Rocha",
        Email = email,
        Password = AuthTestContext.PASSWORD,
        PasswordConfirmation = AuthTestContext.PASSWORD,
        InvitationToken = token
    };
}
