using System.IdentityModel.Tokens.Jwt;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Moq;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.DTO.Auth;
using Pontua.Tests.Domain.Support;
using Pontua.Tests.Support;

namespace Pontua.Tests.Domain;

/// <summary>T022 (US2): recuperação de senha por link (R-06, FR-017 a FR-020).</summary>
public class PasswordResetServiceTests
{
    private const string NEW_PASSWORD = "nova-senha-456";
    private readonly AuthTestContext _ctx = new();
    private readonly ListLogger<PasswordResetService> _log = new();

    private PasswordResetService Sut() => _ctx.PasswordResetService(_log);

    private static PasswordResetInfo Reset(string token, string password = NEW_PASSWORD, string? confirmation = null) => new()
    {
        Token = token,
        Password = password,
        PasswordConfirmation = confirmation ?? password
    };

    /// <summary>Token do último link enviado (lido do fragmento, como faz a página).</summary>
    private string LastToken()
    {
        var url = _ctx.SentNow.Last(s => s.Type == EmailType.PasswordReset).Values["resetUrl"];
        return url[(url.IndexOf("#token=", StringComparison.Ordinal) + "#token=".Length)..];
    }

    [Fact]
    public async Task Forgot_ShouldCompleteTheSameWay_ForExistingUnknownGoogleAndRateLimitedEmails()
    {
        _ctx.AddUser("ana@ex.com");
        _ctx.AddUser("google@ex.com", password: null, googleSubject: "g-1");
        var limited = _ctx.AddUser("limite@ex.com");
        for (var i = 0; i < PasswordResetService.HOURLY_LIMIT; i++)
            _ctx.Resets.Add(new PasswordReset { PasswordResetId = 100 + i, UserId = limited.UserId, TokenHash = $"h{i}", CreatedAt = _ctx.Now.AddMinutes(-10) });

        foreach (var email in new[] { "ana@ex.com", "ninguem@ex.com", "google@ex.com", "limite@ex.com" })
        {
            var act = () => Sut().ForgotAsync(new PasswordForgotInfo { Email = email });
            await act.Should().NotThrowAsync($"a resposta é sempre 202 ({email})");
        }

        _ctx.SentNow.Should().ContainSingle(s => s.Type == EmailType.PasswordReset && s.To == "ana@ex.com");
        _ctx.Enqueued.Should().ContainSingle(e => e.Type == EmailType.PasswordResetGoogle && e.To == "google@ex.com");
        _ctx.SentNow.Should().NotContain(s => s.To == "limite@ex.com" || s.To == "ninguem@ex.com");
    }

    [Fact]
    public async Task Forgot_ShouldSendOneHourLinkInTheFragment_StoringOnlyTheSha256()
    {
        var user = _ctx.AddUser("ana@ex.com");

        await Sut().ForgotAsync(new PasswordForgotInfo { Email = " ANA@ex.com " });

        var sent = _ctx.SentNow.Single();
        sent.Values["firstName"].Should().Be("Ana");
        sent.Values["resetUrl"].Should().StartWith(AuthTestContext.FRONTEND + "/redefinir-senha#token=");
        var token = LastToken();
        token.Should().MatchRegex("^[A-Za-z0-9_-]{43}$", "32 bytes em base64url sem padding");

        var stored = _ctx.Resets.Single();
        stored.UserId.Should().Be(user.UserId);
        stored.TokenHash.Should().MatchRegex("^[0-9a-f]{64}$").And.Be(PasswordResetService.HashToken(token)).And.NotContain(token);
        stored.ExpiresAt.Should().Be(_ctx.Now.AddHours(1));
    }

    [Fact]
    public async Task Forgot_ShouldStopSending_AfterFiveRequestsPerHour()
    {
        _ctx.AddUser("ana@ex.com");
        var start = _ctx.Now;

        for (var i = 0; i < 6; i++)
        {
            _ctx.Now = start.AddMinutes(i);
            await Sut().ForgotAsync(new PasswordForgotInfo { Email = "ana@ex.com" });
        }

        _ctx.SentNow.Should().HaveCount(5);
        _ctx.Resets.Should().HaveCount(5);
    }

    [Fact]
    public async Task Forgot_ForGoogleOnlyAccount_ShouldEnqueueGoogleEmailOncePerHour_WithoutCreatingAToken()
    {
        _ctx.AddUser("ana@gmail.com", password: null, googleSubject: "g-1");

        await Sut().ForgotAsync(new PasswordForgotInfo { Email = "ana@gmail.com" });
        _ctx.Now = _ctx.Now.AddMinutes(5);
        await Sut().ForgotAsync(new PasswordForgotInfo { Email = "ana@gmail.com" });

        var queued = _ctx.Enqueued.Should().ContainSingle().Subject;
        queued.Type.Should().Be(EmailType.PasswordResetGoogle);
        queued.Values.Should().ContainKey("firstName").And.NotContainKey("resetUrl");
        _ctx.Resets.Should().BeEmpty();
        _ctx.SentNow.Should().BeEmpty();
    }

    [Fact]
    public async Task Forgot_ShouldNotFail_WhenTheProviderFails()
    {
        _ctx.AddUser("ana@ex.com");
        _ctx.SendNowOutcome = new EmailSendOutcome(false, "http_503");

        var act = () => Sut().ForgotAsync(new PasswordForgotInfo { Email = "ana@ex.com" });

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Reset_ShouldChangePassword_EndSessions_VerifyEmail_AndEnqueuePasswordChanged()
    {
        var user = _ctx.AddUser("ana@ex.com");
        await Sut().ForgotAsync(new PasswordForgotInfo { Email = "ana@ex.com" });
        _ctx.Now = _ctx.Now.AddMinutes(10);

        await Sut().ResetAsync(Reset(LastToken()));

        _ctx.Hasher.VerifyHashedPassword(user, user.PasswordHash!, NEW_PASSWORD).Should().NotBe(PasswordVerificationResult.Failed);
        user.SessionVersion.Should().Be(2);
        user.EmailVerifiedAt.Should().Be(_ctx.Now, "o link prova a posse da caixa (FR-020)");
        _ctx.Resets.Single().UsedAt.Should().Be(_ctx.Now);
        _ctx.SessionStore.Verify(s => s.Invalidate(user.UserId), Times.Once);

        var changed = _ctx.Enqueued.Should().ContainSingle().Subject;
        changed.Type.Should().Be(EmailType.PasswordChanged);
        changed.To.Should().Be("ana@ex.com");
        changed.Values["firstName"].Should().Be("Ana");
        changed.Values["changedAt"].Should().Be("04/12/2026 às 12:10", "horário de Brasília");
        _ctx.UnitOfWork.Verify(u => u.CommitAsync(), Times.Once);
    }

    [Fact]
    public async Task Reset_ShouldKeepAnExistingEmailVerificationDate()
    {
        var user = _ctx.AddUser("ana@ex.com");
        var verifiedAt = _ctx.Now.AddDays(-3);
        user.EmailVerifiedAt = verifiedAt;
        await Sut().ForgotAsync(new PasswordForgotInfo { Email = "ana@ex.com" });

        await Sut().ResetAsync(Reset(LastToken()));

        user.EmailVerifiedAt.Should().Be(verifiedAt);
    }

    [Fact]
    public async Task Reset_ShouldBeSingleUse()
    {
        _ctx.AddUser("ana@ex.com");
        await Sut().ForgotAsync(new PasswordForgotInfo { Email = "ana@ex.com" });
        var token = LastToken();
        await Sut().ResetAsync(Reset(token));

        var again = () => Sut().ResetAsync(Reset(token, "outra-senha-789"));

        (await again.Should().ThrowAsync<PasswordResetInvalidException>()).Which.Code.Should().Be("password_reset_invalid");
    }

    [Fact]
    public async Task Reset_ShouldFail_AfterOneHour()
    {
        _ctx.AddUser("ana@ex.com");
        await Sut().ForgotAsync(new PasswordForgotInfo { Email = "ana@ex.com" });
        var token = LastToken();
        _ctx.Now = _ctx.Now.AddHours(1).AddSeconds(1);

        var act = () => Sut().ResetAsync(Reset(token));

        await act.Should().ThrowAsync<PasswordResetInvalidException>();
    }

    [Fact]
    public async Task NewRequest_ShouldInvalidateThePreviousLink()
    {
        _ctx.AddUser("ana@ex.com");
        await Sut().ForgotAsync(new PasswordForgotInfo { Email = "ana@ex.com" });
        var first = LastToken();
        _ctx.Now = _ctx.Now.AddMinutes(2);
        await Sut().ForgotAsync(new PasswordForgotInfo { Email = "ana@ex.com" });
        var second = LastToken();

        var old = () => Sut().ResetAsync(Reset(first));

        await old.Should().ThrowAsync<PasswordResetInvalidException>();
        await Sut().ResetAsync(Reset(second));
    }

    [Theory]
    [InlineData("nao-existe")]
    [InlineData("   ")]
    public async Task Reset_ShouldFail_ForUnknownOrEmptyToken(string token)
    {
        var act = () => Sut().ResetAsync(Reset(token));

        await act.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task Reset_ShouldReturn400_WhenConfirmationDiffers_WithoutUsingTheToken()
    {
        _ctx.AddUser("ana@ex.com");
        await Sut().ForgotAsync(new PasswordForgotInfo { Email = "ana@ex.com" });

        var act = () => Sut().ResetAsync(Reset(LastToken(), NEW_PASSWORD, "diferente-123"));

        (await act.Should().ThrowAsync<ValidationException>()).Which.Errors
            .Should().ContainSingle(e => e.Field == "passwordConfirmation");
        _ctx.Resets.Single().UsedAt.Should().BeNull();
    }

    [Fact]
    public async Task ChangePassword_ShouldIncrementSessionVersion_AndReturnTokenWithTheNewSv()
    {
        var user = _ctx.AddUser("ana@ex.com");

        var result = await _ctx.AuthService().ChangePasswordAsync(user.UserId,
            new PasswordUpdateInfo { CurrentPassword = AuthTestContext.PASSWORD, NewPassword = NEW_PASSWORD });

        user.SessionVersion.Should().Be(2);
        new JwtSecurityTokenHandler().ReadJwtToken(result.Token).Claims
            .Single(c => c.Type == TokenService.CLAIM_SESSION_VERSION).Value.Should().Be("2");
        result.User.UserId.Should().Be(user.UserId);
        _ctx.SessionStore.Verify(s => s.Invalidate(user.UserId), Times.Once);
    }

    [Fact]
    public async Task TokenAndLink_ShouldNeverAppearInLogs()
    {
        _ctx.AddUser("ana@ex.com");
        await Sut().ForgotAsync(new PasswordForgotInfo { Email = "ana@ex.com" });
        var token = LastToken();
        await Sut().ResetAsync(Reset(token));
        await Sut().ForgotAsync(new PasswordForgotInfo { Email = "ninguem@ex.com" });

        _log.Messages.Should().NotBeEmpty();
        _log.All.Should().NotContain(token).And.NotContain("redefinir-senha")
            .And.NotContain("ana@ex.com").And.NotContain("ninguem@ex.com");
    }
}
