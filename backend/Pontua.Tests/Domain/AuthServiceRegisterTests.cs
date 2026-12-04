using System.IdentityModel.Tokens.Jwt;
using FluentAssertions;
using Moq;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.DTO.Auth;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Domain;

/// <summary>T013 (US1): cadastro com validação de email, conta Google, contas antigas e assistente de cadastro (R-05, R-08, R-09).</summary>
public class AuthServiceRegisterTests
{
    private const string PASSWORD = AuthTestContext.PASSWORD;
    private readonly AuthTestContext _ctx = new();

    private static RegisterInfo Info(string email = "ana@ex.com", string? confirmation = PASSWORD, string? invitationToken = null) => new()
    {
        Name = "Ana Souza",
        Email = email,
        Password = PASSWORD,
        PasswordConfirmation = confirmation ?? string.Empty,
        InvitationToken = invitationToken
    };

    private static string? Claim(AuthResult result, string type) =>
        new JwtSecurityTokenHandler().ReadJwtToken(result.Token).Claims.FirstOrDefault(c => c.Type == type)?.Value;

    // ---------- Cadastro por email/senha ----------

    [Theory]
    [InlineData("outra-senha-123")]
    [InlineData(null)]
    public async Task Register_ShouldReturn400OnPasswordConfirmation_WhenItDiffersOrIsMissing(string? confirmation)
    {
        var act = () => _ctx.AuthService().RegisterAsync(Info(confirmation: confirmation));

        var ex = (await act.Should().ThrowAsync<ValidationException>()).Which;
        ex.Errors.Should().ContainSingle(e => e.Field == "passwordConfirmation");
        _ctx.Users.Should().BeEmpty();
    }

    [Fact]
    public async Task Register_ShouldCreateAccountRequiringVerification_WithPendingWizard_AndSendTheCode()
    {
        var result = await _ctx.AuthService().RegisterAsync(Info());

        var user = _ctx.Users.Single();
        user.EmailVerificationRequired.Should().BeTrue();
        user.EmailVerifiedAt.Should().BeNull();
        user.OnboardingCompletedAt.Should().BeNull();
        user.SessionVersion.Should().Be(1);

        result.IsNewUser.Should().BeTrue();
        result.User.EmailVerified.Should().BeFalse();
        result.User.EmailVerificationRequired.Should().BeTrue();
        result.User.VerificationEmailSent.Should().BeTrue();
        result.User.Onboarding.Should().BeEquivalentTo(new OnboardingInfo { Pending = true, Step = OnboardingSteps.VERIFY });
        Claim(result, TokenService.CLAIM_EMAIL_VERIFIED).Should().Be("false", "o token só acessa api/auth/* até validar");
        Claim(result, TokenService.CLAIM_SESSION_VERSION).Should().Be("1");
        _ctx.SentNow.Should().ContainSingle(s => s.Type == EmailType.VerificationCode && s.To == "ana@ex.com");
    }

    [Fact]
    public async Task Register_ShouldStillCreateTheAccount_WhenTheProviderFails()
    {
        _ctx.SendNowOutcome = new EmailSendOutcome(false, "http_503");

        var result = await _ctx.AuthService().RegisterAsync(Info());

        _ctx.Users.Should().ContainSingle();
        result.Token.Should().NotBeNullOrEmpty();
        result.User.VerificationEmailSent.Should().BeFalse();
        _ctx.Verifications.Should().BeEmpty("nenhum código ficou valendo; a tela oferece reenviar");
    }

    [Fact]
    public async Task Register_ShouldReturn409EmailInUse_WhenEmailExists()
    {
        _ctx.AddUser("ana@ex.com");

        var act = () => _ctx.AuthService().RegisterAsync(Info("ANA@ex.com"));

        (await act.Should().ThrowAsync<CodedConflictException>()).Which.Code.Should().Be("email_in_use");
    }

    // ---------- Convite (R-09) ----------

    [Fact]
    public async Task Register_WithInvitationForTheSameEmail_ShouldBeVerified_WithoutWizardNorCode()
    {
        _ctx.Invitations.Add(ActiveInvitation("tok-1", inviteeEmail: "ana@ex.com"));

        var result = await _ctx.AuthService().RegisterAsync(Info("Ana@Ex.com", invitationToken: " tok-1 "));

        result.User.EmailVerified.Should().BeTrue();
        result.User.EmailVerificationRequired.Should().BeFalse();
        result.User.Onboarding.Should().BeEquivalentTo(new OnboardingInfo { Pending = false, Step = OnboardingSteps.DONE });
        result.User.VerificationEmailSent.Should().BeNull();
        Claim(result, TokenService.CLAIM_EMAIL_VERIFIED).Should().BeNull();
        _ctx.SentNow.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("outra@ex.com")]
    public async Task Register_WithInvitationWithoutOrForAnotherEmail_ShouldRequireCode_WithoutCompanyWizard(string? inviteeEmail)
    {
        _ctx.Invitations.Add(ActiveInvitation("tok-1", inviteeEmail));

        var result = await _ctx.AuthService().RegisterAsync(Info(invitationToken: "tok-1"));

        result.User.EmailVerified.Should().BeFalse();
        result.User.EmailVerificationRequired.Should().BeTrue();
        result.User.Onboarding.Pending.Should().BeFalse("cadastro por convite não passa pelos passos de empresa/plano");
        result.User.Onboarding.Step.Should().Be(OnboardingSteps.VERIFY);
        _ctx.SentNow.Should().ContainSingle(s => s.Type == EmailType.VerificationCode);
    }

    [Fact]
    public async Task Register_WithExpiredOrUnknownInvitation_ShouldBeANormalSignup()
    {
        var expired = ActiveInvitation("tok-velho", "ana@ex.com");
        expired.ExpiresAt = _ctx.Now.AddDays(-1);
        _ctx.Invitations.Add(expired);

        var withExpired = await _ctx.AuthService().RegisterAsync(Info(invitationToken: "tok-velho"));
        var withUnknown = await _ctx.AuthService().RegisterAsync(Info("bia@ex.com", invitationToken: "nao-existe"));

        withExpired.User.Onboarding.Should().BeEquivalentTo(new OnboardingInfo { Pending = true, Step = OnboardingSteps.VERIFY });
        withUnknown.User.Onboarding.Should().BeEquivalentTo(new OnboardingInfo { Pending = true, Step = OnboardingSteps.VERIFY });
        withExpired.User.EmailVerified.Should().BeFalse();
    }

    // ---------- Google e contas antigas ----------

    [Fact]
    public async Task GoogleNewAccount_ShouldBeVerified_AndStartTheWizardAtCompany()
    {
        _ctx.Google.Setup(g => g.ValidateAsync("id-token"))
            .ReturnsAsync(new GoogleUserInfo { Subject = "g-1", Email = "Ana@Gmail.com", Name = "Ana Souza" });

        var result = await _ctx.AuthService().GoogleLoginAsync(new GoogleLoginInfo { IdToken = "id-token" });

        result.IsNewUser.Should().BeTrue();
        result.User.EmailVerified.Should().BeTrue();
        result.User.EmailVerificationRequired.Should().BeFalse();
        result.User.Onboarding.Should().BeEquivalentTo(new OnboardingInfo { Pending = true, Step = OnboardingSteps.COMPANY });
        Claim(result, TokenService.CLAIM_EMAIL_VERIFIED).Should().BeNull();
        _ctx.SentNow.Should().BeEmpty();
    }

    [Fact]
    public async Task GoogleLinking_ShouldMarkAPendingEmailAsVerified()
    {
        var registered = await _ctx.AuthService().RegisterAsync(Info("ana@gmail.com"));
        _ctx.Google.Setup(g => g.ValidateAsync("id-token"))
            .ReturnsAsync(new GoogleUserInfo { Subject = "g-1", Email = "ana@gmail.com", Name = "Ana" });

        var result = await _ctx.AuthService().GoogleLoginAsync(new GoogleLoginInfo { IdToken = "id-token" });

        result.User.UserId.Should().Be(registered.User.UserId);
        result.User.EmailVerified.Should().BeTrue();
        Claim(result, TokenService.CLAIM_EMAIL_VERIFIED).Should().Be("true");
    }

    [Fact]
    public async Task LegacyAccount_ShouldNotRequireVerification_AndHaveWizardDone()
    {
        _ctx.AddUser("velha@ex.com"); // anterior à 007: sem email validado, onboarding preenchido pela migration

        var result = await _ctx.AuthService().LoginAsync(new LoginInfo { Email = "velha@ex.com", Password = PASSWORD });

        result.User.EmailVerified.Should().BeFalse();
        result.User.EmailVerificationRequired.Should().BeFalse();
        result.User.Onboarding.Should().BeEquivalentTo(new OnboardingInfo { Pending = false, Step = OnboardingSteps.DONE });
        Claim(result, TokenService.CLAIM_EMAIL_VERIFIED).Should().BeNull("contas sem exigência não levam a claim");
    }

    // ---------- Assistente (me + onboarding/complete) ----------

    [Fact]
    public async Task Me_ShouldReturnTheRightStep_InEveryWizardState()
    {
        var auth = _ctx.AuthService();
        var registered = await auth.RegisterAsync(Info());
        var userId = registered.User.UserId;
        var user = _ctx.Users.Single();

        (await auth.GetMeAsync(userId)).Onboarding.Step.Should().Be(OnboardingSteps.VERIFY);

        await auth.ConfirmEmailAsync(userId, new EmailVerificationConfirmInfo { Code = _ctx.LastCode });
        (await auth.GetMeAsync(userId)).Onboarding.Should()
            .BeEquivalentTo(new OnboardingInfo { Pending = true, Step = OnboardingSteps.COMPANY });

        user.OnboardingCompanyId = 100; // POST /api/companies no passo Empresa
        (await auth.GetMeAsync(userId)).Onboarding.Should()
            .BeEquivalentTo(new OnboardingInfo { Pending = true, Step = OnboardingSteps.PLAN, CompanyId = 100 });

        _ctx.OpenPayments.Add(new Payment { PaymentId = 1, CompanyId = 100, Kind = PaymentKind.Contract, Status = PaymentStatus.Pending });
        (await auth.GetMeAsync(userId)).Onboarding.Step.Should().Be(OnboardingSteps.PAYMENT);

        await _ctx.OnboardingService().CompleteAsync(userId);
        (await auth.GetMeAsync(userId)).Onboarding.Should()
            .BeEquivalentTo(new OnboardingInfo { Pending = false, Step = OnboardingSteps.DONE, CompanyId = 100 });
    }

    [Fact]
    public async Task CompleteOnboarding_ShouldBeIdempotent()
    {
        var user = _ctx.AddUser("ana@ex.com", legacy: false);
        user.EmailVerifiedAt = _ctx.Now;
        var completedAt = _ctx.Now;

        await _ctx.OnboardingService().CompleteAsync(user.UserId);
        _ctx.Now = _ctx.Now.AddMinutes(5);
        await _ctx.OnboardingService().CompleteAsync(user.UserId);

        user.OnboardingCompletedAt.Should().Be(completedAt);
        _ctx.UserRepository.Verify(r => r.UpdateAsync(It.IsAny<User>()), Times.Once);
    }

    [Fact]
    public async Task CompleteOnboarding_ShouldReturn403_WhileEmailIsNotVerified()
    {
        var registered = await _ctx.AuthService().RegisterAsync(Info());

        var act = () => _ctx.OnboardingService().CompleteAsync(registered.User.UserId);

        (await act.Should().ThrowAsync<EmailNotVerifiedException>()).Which.Code.Should().Be("email_not_verified");
        _ctx.Users.Single().OnboardingCompletedAt.Should().BeNull();
    }

    private Invitation ActiveInvitation(string token, string? inviteeEmail) => new()
    {
        InvitationId = _ctx.Invitations.Count + 1,
        CompanyId = 100,
        PositionId = 300,
        Token = token,
        InviteeEmail = inviteeEmail,
        ExpiresAt = _ctx.Now.AddDays(7),
        MaxUses = 1,
        CreatedAt = _ctx.Now
    };
}
