using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Pontua.API.Controllers;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.DTO;
using Pontua.DTO.Auth;
using System.Security.Claims;

namespace Pontua.Tests.API;

/// <summary>T013/T022: códigos e campos extras do envelope de erro nas rotas da 007 (contracts/api.md).</summary>
public class AuthVerificationEnvelopeTests
{
    private readonly Mock<IAuthService> _auth = new();
    private readonly Mock<IEmailVerificationService> _verification = new();
    private readonly Mock<IPasswordResetService> _reset = new();
    private readonly Mock<IOnboardingService> _onboarding = new();

    private AuthController Controller()
    {
        var controller = new AuthController(_auth.Object, _verification.Object, _reset.Object, _onboarding.Object);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("sub", "7") }, "test"))
            }
        };
        return controller;
    }

    private static ErrorResult Body(IActionResult result, int status)
    {
        var objectResult = result.Should().BeAssignableTo<ObjectResult>().Subject;
        objectResult.StatusCode.Should().Be(status);
        return objectResult.Value.Should().BeOfType<ErrorResult>().Subject;
    }

    [Fact]
    public async Task Confirm_WrongCode_ShouldReturn400WithCodeAndAttemptsLeft()
    {
        _auth.Setup(a => a.ConfirmEmailAsync(7, It.IsAny<EmailVerificationConfirmInfo>()))
            .ThrowsAsync(VerificationCodeException.Invalid(3));

        var body = Body(await Controller().ConfirmVerificationCode(new EmailVerificationConfirmInfo { Code = "000000" }), 400);

        body.Codigo.Should().Be("verification_code_invalid");
        body.AttemptsLeft.Should().Be(3);
    }

    [Fact]
    public async Task Send_TooSoon_ShouldReturn429WithRetryAfter()
    {
        var controller = Controller();
        _verification.Setup(v => v.SendCodeAsync(7)).ThrowsAsync(new TooManyRequestsException(
            TooManyRequestsException.VERIFICATION_RESEND_TOO_SOON, "Aguarde.", 42));

        var body = Body(await controller.SendVerificationCode(), 429);

        body.Codigo.Should().Be("verification_resend_too_soon");
        body.RetryAfterSeconds.Should().Be(42);
        controller.Response.Headers.RetryAfter.ToString().Should().Be("42");
    }

    [Fact]
    public async Task Send_ProviderDown_ShouldReturn503EmailUnavailable()
    {
        _verification.Setup(v => v.SendCodeAsync(7)).ThrowsAsync(new EmailUnavailableException());

        Body(await Controller().SendVerificationCode(), 503).Codigo.Should().Be("email_unavailable");
    }

    [Fact]
    public async Task Send_ShouldReturn202WithMaskedEmail()
    {
        _verification.Setup(v => v.SendCodeAsync(7))
            .ReturnsAsync(new EmailVerificationSentInfo { ResendAvailableInSeconds = 60, SentTo = "a***@ex.com" });

        var result = await Controller().SendVerificationCode();

        var objectResult = result.Should().BeOfType<ObjectResult>().Subject;
        objectResult.StatusCode.Should().Be(202);
        objectResult.Value.Should().BeOfType<EmailVerificationSentInfo>().Which.SentTo.Should().Be("a***@ex.com");
    }

    [Fact]
    public async Task ChangeEmail_InUse_ShouldReturn409WithCode()
    {
        _verification.Setup(v => v.ChangeEmailAsync(7, It.IsAny<EmailChangeInfo>()))
            .ThrowsAsync(new CodedConflictException(CodedConflictException.EMAIL_IN_USE, "Este e-mail já está em uso."));

        Body(await Controller().ChangeVerificationEmail(new EmailChangeInfo { Email = "b@ex.com" }), 409)
            .Codigo.Should().Be("email_in_use");
    }

    [Fact]
    public async Task Forgot_ShouldAlwaysReturn202()
    {
        var result = await Controller().ForgotPassword(new PasswordForgotInfo { Email = "x@ex.com" });

        result.Should().BeOfType<StatusCodeResult>().Which.StatusCode.Should().Be(202);
    }

    [Fact]
    public async Task Reset_Invalid_ShouldReturn400PasswordResetInvalid()
    {
        _reset.Setup(r => r.ResetAsync(It.IsAny<PasswordResetInfo>())).ThrowsAsync(new PasswordResetInvalidException());

        Body(await Controller().ResetPassword(new PasswordResetInfo()), 400).Codigo.Should().Be("password_reset_invalid");
    }

    [Fact]
    public async Task ChangePassword_ShouldReturn200WithAuthResult()
    {
        _auth.Setup(a => a.ChangePasswordAsync(7, It.IsAny<PasswordUpdateInfo>()))
            .ReturnsAsync(new AuthResult { Token = "novo" });

        var result = await Controller().ChangePassword(new PasswordUpdateInfo { NewPassword = "x" });

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeOfType<AuthResult>().Which.Token.Should().Be("novo");
    }

    [Fact]
    public async Task CompleteOnboarding_ShouldReturn204()
    {
        (await Controller().CompleteOnboarding()).Should().BeOfType<NoContentResult>();
        _onboarding.Verify(o => o.CompleteAsync(7), Times.Once);
    }
}
