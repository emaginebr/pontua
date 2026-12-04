using FluentAssertions;
using Moq;
using Pontua.Domain.Enums;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.DTO.Auth;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Domain;

/// <summary>
/// T026 (US3): email de confirmação de criação de conta (<c>account-created</c>) uma única vez — validação por código,
/// conta Google nova, email validado pelo convite (cadastro) ou pela redefinição de senha — garantido por
/// <c>welcome_email_sent_at</c> e pela chave <c>account-created:{userId}</c> (FR-021).
/// </summary>
public class AccountEmailTests
{
    private const string PASSWORD = AuthTestContext.PASSWORD;
    private readonly AuthTestContext _ctx = new();

    private static RegisterInfo Info(string email = "ana@ex.com", string? invitationToken = null) => new()
    {
        Name = "Ana Souza",
        Email = email,
        Password = PASSWORD,
        PasswordConfirmation = PASSWORD,
        InvitationToken = invitationToken
    };

    private List<(EmailType Type, string To, IReadOnlyDictionary<string, string> Values, string? DedupeKey)> Welcomes =>
        _ctx.Enqueued.Where(e => e.Type == EmailType.AccountCreated).ToList();

    private void ShouldHaveSingleWelcome(User user)
    {
        var welcome = Welcomes.Should().ContainSingle().Which;
        welcome.To.Should().Be(user.Email);
        welcome.DedupeKey.Should().Be($"account-created:{user.UserId}");
        welcome.Values.Should().BeEquivalentTo(new Dictionary<string, string> { ["firstName"] = "Ana" });
        user.WelcomeEmailSentAt.Should().Be(_ctx.Now);
    }

    // ---------- Validação por código ----------

    [Fact]
    public async Task VerifyByCode_ShouldEnqueueAccountCreated_Once()
    {
        await _ctx.AuthService().RegisterAsync(Info());
        var user = _ctx.Users.Single();
        Welcomes.Should().BeEmpty("a conta ainda não validou o email");

        await _ctx.AuthService().ConfirmEmailAsync(user.UserId, new EmailVerificationConfirmInfo { Code = _ctx.LastCode });

        ShouldHaveSingleWelcome(user);
    }

    [Fact]
    public async Task VerifyByCode_ThenLinkGoogle_ShouldNotSendASecondWelcome()
    {
        await _ctx.AuthService().RegisterAsync(Info("ana@gmail.com"));
        var user = _ctx.Users.Single();
        await _ctx.AuthService().ConfirmEmailAsync(user.UserId, new EmailVerificationConfirmInfo { Code = _ctx.LastCode });
        _ctx.Google.Setup(g => g.ValidateAsync("id-token"))
            .ReturnsAsync(new GoogleUserInfo { Subject = "g-1", Email = "ana@gmail.com", Name = "Ana Souza" });

        await _ctx.AuthService().GoogleLoginAsync(new GoogleLoginInfo { IdToken = "id-token" });

        Welcomes.Should().ContainSingle();
    }

    [Fact]
    public async Task VerifyByCode_ShouldEnqueueInsideTheTransaction()
    {
        await _ctx.AuthService().RegisterAsync(Info());
        var user = _ctx.Users.Single();
        var sequence = new List<string>();
        _ctx.UnitOfWork.Setup(u => u.BeginTransactionAsync()).Callback(() => sequence.Add("begin")).Returns(Task.CompletedTask);
        _ctx.UnitOfWork.Setup(u => u.CommitAsync()).Callback(() => sequence.Add("commit")).Returns(Task.CompletedTask);
        _ctx.Outbox.Invocations.Clear();
        _ctx.Outbox.Setup(o => o.EnqueueAsync(EmailType.AccountCreated, It.IsAny<string>(), It.IsAny<string?>(),
                It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<string?>(), It.IsAny<long?>(), It.IsAny<long?>()))
            .Callback(() => sequence.Add("enqueue"))
            .ReturnsAsync(true);

        await _ctx.AuthService().ConfirmEmailAsync(user.UserId, new EmailVerificationConfirmInfo { Code = _ctx.LastCode });

        sequence.Should().Equal("begin", "enqueue", "commit");
    }

    // ---------- Conta Google ----------

    [Fact]
    public async Task NewGoogleAccount_ShouldEnqueueAccountCreated_OnlyOnCreation()
    {
        _ctx.Google.Setup(g => g.ValidateAsync("id-token"))
            .ReturnsAsync(new GoogleUserInfo { Subject = "g-1", Email = "ana@gmail.com", Name = "Ana Souza" });

        await _ctx.AuthService().GoogleLoginAsync(new GoogleLoginInfo { IdToken = "id-token" });
        await _ctx.AuthService().GoogleLoginAsync(new GoogleLoginInfo { IdToken = "id-token" });

        ShouldHaveSingleWelcome(_ctx.Users.Single());
    }

    [Fact]
    public async Task GoogleLinkedToPendingAccount_ShouldEnqueueAccountCreated()
    {
        await _ctx.AuthService().RegisterAsync(Info("ana@gmail.com"));
        _ctx.Google.Setup(g => g.ValidateAsync("id-token"))
            .ReturnsAsync(new GoogleUserInfo { Subject = "g-1", Email = "ana@gmail.com", Name = "Ana Souza" });

        await _ctx.AuthService().GoogleLoginAsync(new GoogleLoginInfo { IdToken = "id-token" });

        ShouldHaveSingleWelcome(_ctx.Users.Single());
    }

    [Fact]
    public async Task GoogleLinkedToLegacyAccount_ShouldNotSendWelcome()
    {
        _ctx.AddUser("ana@gmail.com");
        _ctx.Google.Setup(g => g.ValidateAsync("id-token"))
            .ReturnsAsync(new GoogleUserInfo { Subject = "g-1", Email = "ana@gmail.com", Name = "Ana Souza" });

        await _ctx.AuthService().GoogleLoginAsync(new GoogleLoginInfo { IdToken = "id-token" });

        Welcomes.Should().BeEmpty("contas anteriores à 007 já existiam");
    }

    // ---------- Convite ----------

    [Fact]
    public async Task RegisterByInvitation_WithTheSameEmail_ShouldEnqueueAccountCreated()
    {
        _ctx.Invitations.Add(Invitation("tok-1", "ana@ex.com"));

        await _ctx.AuthService().RegisterAsync(Info("Ana@Ex.com", invitationToken: "tok-1"));

        ShouldHaveSingleWelcome(_ctx.Users.Single());
    }

    [Fact]
    public async Task RegisterByInvitation_WithAnotherEmail_ShouldWaitForTheCode()
    {
        _ctx.Invitations.Add(Invitation("tok-1", "bia@ex.com"));

        await _ctx.AuthService().RegisterAsync(Info("ana@ex.com", invitationToken: "tok-1"));
        Welcomes.Should().BeEmpty();

        var user = _ctx.Users.Single();
        await _ctx.AuthService().ConfirmEmailAsync(user.UserId, new EmailVerificationConfirmInfo { Code = _ctx.LastCode });
        ShouldHaveSingleWelcome(user);
    }

    // ---------- Redefinição de senha ----------

    [Fact]
    public async Task PasswordReset_OfPendingAccount_ShouldVerifyAndEnqueueAccountCreated_Once()
    {
        await _ctx.AuthService().RegisterAsync(Info());
        var user = _ctx.Users.Single();

        await ResetPasswordAsync("ana@ex.com");
        await ResetPasswordAsync("ana@ex.com");

        user.EmailVerifiedAt.Should().NotBeNull();
        ShouldHaveSingleWelcome(user);
        _ctx.Enqueued.Count(e => e.Type == EmailType.PasswordChanged).Should().Be(2);
    }

    [Fact]
    public async Task PasswordReset_OfLegacyAccount_ShouldNotSendWelcome()
    {
        _ctx.AddUser("ana@ex.com");

        await ResetPasswordAsync("ana@ex.com");

        Welcomes.Should().BeEmpty();
        _ctx.Enqueued.Should().ContainSingle(e => e.Type == EmailType.PasswordChanged);
    }

    [Fact]
    public async Task WelcomeAlreadySent_ShouldNeverBeEnqueuedAgain()
    {
        await _ctx.AuthService().RegisterAsync(Info());
        var user = _ctx.Users.Single();
        user.WelcomeEmailSentAt = _ctx.Now.AddDays(-1);

        await _ctx.AuthService().ConfirmEmailAsync(user.UserId, new EmailVerificationConfirmInfo { Code = _ctx.LastCode });

        Welcomes.Should().BeEmpty();
    }

    private async Task ResetPasswordAsync(string email)
    {
        var service = _ctx.PasswordResetService();
        await service.ForgotAsync(new PasswordForgotInfo { Email = email });
        var url = _ctx.SentNow.Last(s => s.Type == EmailType.PasswordReset).Values["resetUrl"];
        var token = url[(url.IndexOf("#token=", StringComparison.Ordinal) + "#token=".Length)..];
        await service.ResetAsync(new PasswordResetInfo { Token = token, Password = "nova-senha-456", PasswordConfirmation = "nova-senha-456" });
    }

    private Invitation Invitation(string token, string? inviteeEmail) => new()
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
