using System.IdentityModel.Tokens.Jwt;
using FluentAssertions;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.DTO.Auth;
using Pontua.Tests.Domain.Support;
using Pontua.Tests.Support;

namespace Pontua.Tests.Domain;

/// <summary>T013 (US1): código de verificação de email (R-05, FR-008/FR-009/FR-015).</summary>
public class EmailVerificationServiceTests
{
    private readonly AuthTestContext _ctx = new();
    private readonly ListLogger<EmailVerificationService> _log = new();

    /// <summary>Conta nova da 007 com validação pendente e um código já enviado.</summary>
    private async Task<User> RegisterAsync(string email = "ana@ex.com")
    {
        var result = await _ctx.AuthService(verificationLogger: _log).RegisterAsync(new RegisterInfo
        {
            Name = "Ana Souza", Email = email, Password = AuthTestContext.PASSWORD, PasswordConfirmation = AuthTestContext.PASSWORD
        });
        return _ctx.Users.Single(u => u.UserId == result.User.UserId);
    }

    private EmailVerificationService Sut() => _ctx.VerificationService(_log);

    private static string WrongCode(string code) => code == "000000" ? "111111" : "000000";

    [Fact]
    public async Task Register_ShouldSendSixDigitCode_StoringOnlyItsHmac()
    {
        var user = await RegisterAsync();

        var sent = _ctx.SentNow.Should().ContainSingle().Subject;
        sent.Type.Should().Be(EmailType.VerificationCode);
        sent.To.Should().Be("ana@ex.com");
        sent.Values["firstName"].Should().Be("Ana");
        var code = sent.Values["code"];
        code.Should().MatchRegex("^[0-9]{6}$");

        var stored = _ctx.Verifications.Single();
        stored.UserId.Should().Be(user.UserId);
        stored.Email.Should().Be("ana@ex.com");
        stored.CodeHash.Should().MatchRegex("^[0-9a-f]{64}$").And.NotContain(code);
        stored.CodeHash.Should().Be(Sut().ComputeHash(user.UserId, code));
        stored.ExpiresAt.Should().Be(_ctx.Now.AddMinutes(15));
    }

    [Fact]
    public async Task Confirm_ShouldVerifyEmail_AndReturnTokenWithoutRestriction()
    {
        var user = await RegisterAsync();

        var result = await _ctx.AuthService().ConfirmEmailAsync(user.UserId, new EmailVerificationConfirmInfo { Code = _ctx.LastCode });

        user.EmailVerifiedAt.Should().Be(_ctx.Now);
        _ctx.Verifications.Single().ConsumedAt.Should().Be(_ctx.Now);
        result.User.EmailVerified.Should().BeTrue();
        result.User.Onboarding.Step.Should().Be(OnboardingSteps.COMPANY);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(result.Token);
        jwt.Claims.Single(c => c.Type == TokenService.CLAIM_EMAIL_VERIFIED).Value.Should().Be("true");
    }

    [Fact]
    public async Task Confirm_ShouldRejectWrongCode_WithAttemptsLeft()
    {
        var user = await RegisterAsync();

        var act = () => Sut().ConfirmAsync(user.UserId, new EmailVerificationConfirmInfo { Code = WrongCode(_ctx.LastCode) });

        var ex = (await act.Should().ThrowAsync<VerificationCodeException>()).Which;
        ex.Code.Should().Be(VerificationCodeException.INVALID);
        ex.AttemptsLeft.Should().Be(4);
        user.EmailVerifiedAt.Should().BeNull();
        _ctx.Verifications.Single().Attempts.Should().Be(1);
    }

    [Fact]
    public async Task Confirm_ShouldLockTheCode_AfterFiveWrongAttempts_EvenForTheRightCodeAfterwards()
    {
        var user = await RegisterAsync();
        var code = _ctx.LastCode;
        var sut = Sut();

        for (var i = 1; i <= 4; i++)
        {
            var wrong = () => sut.ConfirmAsync(user.UserId, new EmailVerificationConfirmInfo { Code = WrongCode(code) });
            (await wrong.Should().ThrowAsync<VerificationCodeException>()).Which.AttemptsLeft.Should().Be(5 - i);
        }

        var fifth = () => sut.ConfirmAsync(user.UserId, new EmailVerificationConfirmInfo { Code = WrongCode(code) });
        (await fifth.Should().ThrowAsync<VerificationCodeException>()).Which.Code.Should().Be(VerificationCodeException.LOCKED);

        var right = () => sut.ConfirmAsync(user.UserId, new EmailVerificationConfirmInfo { Code = code });
        (await right.Should().ThrowAsync<VerificationCodeException>()).Which.Code.Should().Be(VerificationCodeException.LOCKED);
        user.EmailVerifiedAt.Should().BeNull();
    }

    [Fact]
    public async Task Confirm_ShouldRejectExpiredCode()
    {
        var user = await RegisterAsync();
        var code = _ctx.LastCode;
        _ctx.Now = _ctx.Now.AddMinutes(15).AddSeconds(1);

        var act = () => Sut().ConfirmAsync(user.UserId, new EmailVerificationConfirmInfo { Code = code });

        (await act.Should().ThrowAsync<VerificationCodeException>()).Which.Code.Should().Be(VerificationCodeException.EXPIRED);
    }

    [Fact]
    public async Task Confirm_ShouldRejectBadFormat_WithoutSpendingAnAttempt()
    {
        var user = await RegisterAsync();

        var act = () => Sut().ConfirmAsync(user.UserId, new EmailVerificationConfirmInfo { Code = "12a45" });

        (await act.Should().ThrowAsync<ValidationException>()).Which.Should().NotBeOfType<VerificationCodeException>();
        _ctx.Verifications.Single().Attempts.Should().Be(0);
    }

    [Fact]
    public async Task Resend_ShouldReplaceThePreviousCode()
    {
        var user = await RegisterAsync();
        var first = _ctx.LastCode;
        _ctx.Now = _ctx.Now.AddSeconds(61);

        var info = await Sut().SendCodeAsync(user.UserId);

        info.ResendAvailableInSeconds.Should().Be(60);
        info.SentTo.Should().Be("a***@ex.com");
        _ctx.Verifications.Should().HaveCount(2);
        _ctx.Verifications[0].SupersededAt.Should().Be(_ctx.Now);
        if (first != _ctx.LastCode)
        {
            var old = () => Sut().ConfirmAsync(user.UserId, new EmailVerificationConfirmInfo { Code = first });
            await old.Should().ThrowAsync<VerificationCodeException>();
        }

        await Sut().ConfirmAsync(user.UserId, new EmailVerificationConfirmInfo { Code = _ctx.LastCode });
        user.EmailVerifiedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task Resend_ShouldReturn429_WhenLessThan60SecondsHavePassed()
    {
        var user = await RegisterAsync();
        _ctx.Now = _ctx.Now.AddSeconds(20);

        var act = () => Sut().SendCodeAsync(user.UserId);

        var ex = (await act.Should().ThrowAsync<TooManyRequestsException>()).Which;
        ex.Code.Should().Be(TooManyRequestsException.VERIFICATION_RESEND_TOO_SOON);
        ex.RetryAfterSeconds.Should().Be(40);
        _ctx.SentNow.Should().HaveCount(1);
    }

    [Fact]
    public async Task Resend_ShouldReturn429_OnTheSixthCodeWithinAnHour()
    {
        var user = await RegisterAsync();
        var start = _ctx.Now;
        for (var i = 1; i <= 4; i++)
        {
            _ctx.Now = start.AddMinutes(2 * i);
            await Sut().SendCodeAsync(user.UserId);
        }

        _ctx.Now = start.AddMinutes(10);
        var act = () => Sut().SendCodeAsync(user.UserId);

        var ex = (await act.Should().ThrowAsync<TooManyRequestsException>()).Which;
        ex.Code.Should().Be(TooManyRequestsException.VERIFICATION_HOURLY_LIMIT);
        ex.RetryAfterSeconds.Should().Be(50 * 60, "o primeiro código da janela sai dela 60 min depois de criado");
        _ctx.SentNow.Should().HaveCount(5);

        _ctx.Now = start.AddMinutes(60).AddSeconds(1);
        await Sut().SendCodeAsync(user.UserId);
        _ctx.SentNow.Should().HaveCount(6);
    }

    [Fact]
    public async Task Send_ShouldReturn503_AndKeepThePreviousCode_WhenTheProviderFails()
    {
        var user = await RegisterAsync();
        var first = _ctx.LastCode;
        _ctx.Now = _ctx.Now.AddSeconds(61);
        _ctx.SendNowOutcome = new EmailSendOutcome(false, "http_503");

        var act = () => Sut().SendCodeAsync(user.UserId);

        (await act.Should().ThrowAsync<EmailUnavailableException>()).Which.Code.Should().Be("email_unavailable");
        _ctx.Verifications.Should().ContainSingle().Which.SupersededAt.Should().BeNull();
        await Sut().ConfirmAsync(user.UserId, new EmailVerificationConfirmInfo { Code = first });
        user.EmailVerifiedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task Send_ShouldReturn409_WhenEmailIsAlreadyVerified()
    {
        var user = await RegisterAsync();
        await Sut().ConfirmAsync(user.UserId, new EmailVerificationConfirmInfo { Code = _ctx.LastCode });

        var send = () => Sut().SendCodeAsync(user.UserId);
        var confirm = () => Sut().ConfirmAsync(user.UserId, new EmailVerificationConfirmInfo { Code = "123456" });
        var change = () => Sut().ChangeEmailAsync(user.UserId, new EmailChangeInfo { Email = "nova@ex.com" });

        (await send.Should().ThrowAsync<CodedConflictException>()).Which.Code.Should().Be("email_already_verified");
        (await confirm.Should().ThrowAsync<CodedConflictException>()).Which.Code.Should().Be("email_already_verified");
        (await change.Should().ThrowAsync<CodedConflictException>()).Which.Code.Should().Be("email_already_verified");
    }

    [Fact]
    public async Task ChangeEmail_ShouldUpdateEmail_SendNewCode_AndInvalidateTheOldOne()
    {
        var user = await RegisterAsync("ana@exx.com");
        var oldCode = _ctx.LastCode;
        _ctx.Now = _ctx.Now.AddSeconds(5); // correção logo em seguida: o intervalo de 60 s não se aplica à troca

        var info = await Sut().ChangeEmailAsync(user.UserId, new EmailChangeInfo { Email = " Ana@EX.com " });

        user.Email.Should().Be("ana@ex.com");
        info.SentTo.Should().Be("a***@ex.com");
        _ctx.SentNow.Last().To.Should().Be("ana@ex.com");
        _ctx.Verifications[0].SupersededAt.Should().NotBeNull();
        _ctx.Verifications[1].Email.Should().Be("ana@ex.com");
        if (oldCode != _ctx.LastCode)
        {
            var old = () => Sut().ConfirmAsync(user.UserId, new EmailVerificationConfirmInfo { Code = oldCode });
            await old.Should().ThrowAsync<VerificationCodeException>();
        }

        await Sut().ConfirmAsync(user.UserId, new EmailVerificationConfirmInfo { Code = _ctx.LastCode });
        user.EmailVerifiedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task ChangeEmail_ShouldReturn409_WhenEmailBelongsToAnotherAccount()
    {
        _ctx.AddUser("bia@ex.com");
        var user = await RegisterAsync();

        var act = () => Sut().ChangeEmailAsync(user.UserId, new EmailChangeInfo { Email = "BIA@ex.com" });

        (await act.Should().ThrowAsync<CodedConflictException>()).Which.Code.Should().Be("email_in_use");
        user.Email.Should().Be("ana@ex.com");
    }

    [Fact]
    public async Task ChangeEmail_ShouldBeRefused_ForAccountsWithoutPendingVerification()
    {
        var legacy = _ctx.AddUser("velha@ex.com"); // conta anterior à 007, sem email validado

        var act = () => Sut().ChangeEmailAsync(legacy.UserId, new EmailChangeInfo { Email = "nova@ex.com" });

        await act.Should().ThrowAsync<CodedConflictException>();
        legacy.Email.Should().Be("velha@ex.com");
    }

    [Fact]
    public async Task Code_ShouldNeverAppearInLogs()
    {
        var user = await RegisterAsync();
        var code = _ctx.LastCode;
        var sut = Sut();
        var wrong = () => sut.ConfirmAsync(user.UserId, new EmailVerificationConfirmInfo { Code = WrongCode(code) });
        await wrong.Should().ThrowAsync<VerificationCodeException>();
        _ctx.Now = _ctx.Now.AddSeconds(61);
        await sut.SendCodeAsync(user.UserId);
        var second = _ctx.LastCode;
        await sut.ConfirmAsync(user.UserId, new EmailVerificationConfirmInfo { Code = second });

        _log.Messages.Should().NotBeEmpty();
        _log.All.Should().NotContain(code).And.NotContain(second).And.NotContain("ana@ex.com");
    }
}
