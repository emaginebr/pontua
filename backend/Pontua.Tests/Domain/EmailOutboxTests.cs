using System.Text.Json;
using FluentAssertions;
using Moq;
using Pontua.Domain.Enums;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.DTO.Email;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Infra.Interfaces.Repository;
using Pontua.Tests.Support;

namespace Pontua.Tests.Domain;

/// <summary>
/// Outbox de emails (007, R-03 / T009): enfileira na transação com <c>dedupe_key</c> e acorda o dispatcher depois do
/// commit; tipos com segredo só pelo envio imediato (3 tentativas), registrados sem payload e sem segredo em log.
/// </summary>
public class EmailOutboxTests
{
    private static readonly DateTime NOW = new(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc);
    private const string CODE = "482913";

    private readonly Mock<IEmailMessageRepository<EmailMessage>> _repository = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IEmailDispatchSignal> _signal = new();
    private readonly Mock<IEmailAppService> _email = new();
    private readonly Mock<IEmailTemplateRenderer> _renderer = new();
    private readonly Mock<IClock> _clock = new();
    private readonly ListLogger<EmailOutbox> _logger = new();
    private readonly List<EmailMessage> _inserted = new();
    private readonly List<Func<Task>> _afterCommit = new();

    public EmailOutboxTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(NOW);
        _repository.Setup(r => r.TryInsertAsync(It.IsAny<EmailMessage>())).ReturnsAsync((EmailMessage m) =>
        {
            m.EmailMessageId = _inserted.Count + 1;
            _inserted.Add(m);
            return true;
        });
        _unitOfWork.Setup(u => u.AfterCommit(It.IsAny<Func<Task>>())).Callback((Func<Task> a) => _afterCommit.Add(a));
        _renderer.Setup(r => r.Render(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, string>>()))
            .Returns((string template, string recipientEmail, IReadOnlyDictionary<string, string> values) => new EmailContentInfo
            {
                Subject = "Seu código de verificação",
                Html = $"<p>{string.Join(",", values.Values)}</p>",
                Text = string.Join(",", values.Values)
            });
    }

    private EmailOutbox Sut() =>
        new(_repository.Object, _unitOfWork.Object, _signal.Object, _email.Object, _renderer.Object, _clock.Object, _logger);

    // ---------- EnqueueAsync ----------

    [Fact]
    public async Task Enqueue_ShouldInsertPendingWithPayload_AndSignalOnlyAfterCommit()
    {
        _unitOfWork.Setup(u => u.HasActiveTransaction).Returns(true);

        var queued = await Sut().EnqueueAsync(EmailType.Invitation, "  Bia@Ex.com ", " Bia ",
            new Dictionary<string, string> { ["inviterName"] = "Ana", ["companyName"] = "Padaria" },
            dedupeKey: "invitation:9", companyId: 3, userId: 7);

        queued.Should().BeTrue();
        var message = _inserted.Single();
        message.Type.Should().Be(EmailType.Invitation);
        message.ToEmail.Should().Be("bia@ex.com");
        message.ToName.Should().Be("Bia");
        message.Status.Should().Be(EmailStatus.Pending);
        message.NextAttemptAt.Should().Be(NOW);
        message.Attempts.Should().Be(0);
        message.DedupeKey.Should().Be("invitation:9");
        message.CompanyId.Should().Be(3);
        message.UserId.Should().Be(7);
        JsonSerializer.Deserialize<Dictionary<string, string>>(message.Payload!)!["companyName"].Should().Be("Padaria");

        _signal.Verify(s => s.Notify(), Times.Never, "o dispatcher só enxerga a linha depois do commit");
        await _afterCommit.Single()();
        _signal.Verify(s => s.Notify(), Times.Once);
    }

    [Fact]
    public async Task Enqueue_WithoutTransaction_ShouldSignalRightAway()
    {
        await Sut().EnqueueAsync(EmailType.AccountCreated, "a@ex.com", "Ana", new Dictionary<string, string>());

        _signal.Verify(s => s.Notify(), Times.Once);
        _afterCommit.Should().BeEmpty();
    }

    [Fact]
    public async Task Enqueue_DuplicateDedupeKey_ShouldReturnFalse_AndNotSignal()
    {
        _repository.Setup(r => r.TryInsertAsync(It.IsAny<EmailMessage>())).ReturnsAsync(false);

        var queued = await Sut().EnqueueAsync(EmailType.AccountCreated, "a@ex.com", null, new Dictionary<string, string>(),
            dedupeKey: "account-created:7");

        queued.Should().BeFalse();
        _signal.Verify(s => s.Notify(), Times.Never);
    }

    [Theory]
    [InlineData(EmailType.VerificationCode)]
    [InlineData(EmailType.PasswordReset)]
    public async Task Enqueue_SecretTypes_ShouldBeRefused(EmailType type)
    {
        var act = () => Sut().EnqueueAsync(type, "a@ex.com", null, new Dictionary<string, string> { ["code"] = CODE });

        await act.Should().ThrowAsync<InvalidOperationException>();
        _inserted.Should().BeEmpty();
    }

    // ---------- SendNowAsync ----------

    [Fact]
    public async Task SendNow_Success_ShouldSendRenderedMessage_AndRecordWithoutPayload()
    {
        EmailMessageInfo? sent = null;
        _email.Setup(e => e.SendAsync(It.IsAny<EmailMessageInfo>(), It.IsAny<CancellationToken>()))
            .Callback((EmailMessageInfo m, CancellationToken _) => sent = m)
            .ReturnsAsync(new EmailSendResult { ProviderMessageId = "msg_1" });

        var outcome = await Sut().SendNowAsync(EmailType.VerificationCode, "Ana@Ex.com", "Ana",
            new Dictionary<string, string> { ["code"] = CODE }, userId: 7);

        outcome.Sent.Should().BeTrue();
        _renderer.Verify(r => r.Render("email-verification-code", It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, string>>()));
        sent!.ToEmail.Should().Be("ana@ex.com");
        sent.Text.Should().Contain(CODE);
        sent.Template.Should().Be("email-verification-code");
        sent.ContainsSecret.Should().BeTrue();

        var record = _inserted.Single();
        record.Payload.Should().BeNull("o código nunca é gravado");
        record.Status.Should().Be(EmailStatus.Sent);
        record.Attempts.Should().Be(1);
        record.ProviderMessageId.Should().Be("msg_1");
        record.SentAt.Should().Be(NOW);
        record.UserId.Should().Be(7);
        _logger.All.Should().NotContain(CODE).And.NotContain("ana@ex.com");
    }

    [Fact]
    public async Task SendNow_TransientFailures_ShouldRetryUpToThreeTimes_ThenRecordFailed()
    {
        _email.Setup(e => e.SendAsync(It.IsAny<EmailMessageInfo>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EmailDeliveryException("http_503", isTransient: true));

        var outcome = await Sut().SendNowAsync(EmailType.PasswordReset, "a@ex.com", null,
            new Dictionary<string, string> { ["resetUrl"] = "https://pontua.site/redefinir-senha#token=SECRET" });

        outcome.Sent.Should().BeFalse();
        outcome.ErrorCode.Should().Be("http_503");
        _email.Verify(e => e.SendAsync(It.IsAny<EmailMessageInfo>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
        var record = _inserted.Single();
        record.Status.Should().Be(EmailStatus.Failed);
        record.Attempts.Should().Be(3);
        record.LastError.Should().Be("http_503");
        record.Payload.Should().BeNull();
        _logger.All.Should().NotContain("SECRET");
    }

    [Fact]
    public async Task SendNow_TransientThenSuccess_ShouldStopRetrying()
    {
        _email.SetupSequence(e => e.SendAsync(It.IsAny<EmailMessageInfo>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EmailDeliveryException("timeout", isTransient: true))
            .ReturnsAsync(new EmailSendResult { ProviderMessageId = "msg_2" });

        var outcome = await Sut().SendNowAsync(EmailType.VerificationCode, "a@ex.com", null,
            new Dictionary<string, string> { ["code"] = CODE });

        outcome.Should().Be(EmailSendOutcome.Success);
        _inserted.Single().Attempts.Should().Be(2);
        _inserted.Single().LastError.Should().BeNull();
    }

    [Fact]
    public async Task SendNow_PermanentFailure_ShouldNotRetry()
    {
        _email.Setup(e => e.SendAsync(It.IsAny<EmailMessageInfo>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EmailDeliveryException("http_422", isTransient: false));

        var outcome = await Sut().SendNowAsync(EmailType.VerificationCode, "a@ex.com", null,
            new Dictionary<string, string> { ["code"] = CODE });

        outcome.ErrorCode.Should().Be("http_422");
        _email.Verify(e => e.SendAsync(It.IsAny<EmailMessageInfo>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SendNow_TemplateError_ShouldNotCallTheProvider_NorLogTheValues()
    {
        _renderer.Setup(r => r.Render(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, string>>()))
            .Throws(new InvalidOperationException($"Placeholder sem valor perto de {CODE}"));

        var outcome = await Sut().SendNowAsync(EmailType.VerificationCode, "a@ex.com", null,
            new Dictionary<string, string> { ["code"] = CODE });

        outcome.ErrorCode.Should().Be("template_error");
        _email.VerifyNoOtherCalls();
        _inserted.Single().Status.Should().Be(EmailStatus.Failed);
        _inserted.Single().Attempts.Should().Be(0);
        _logger.All.Should().NotContain(CODE);
    }

    [Fact]
    public void EveryEmailType_ShouldHaveATemplateName_AndOnlyCodeAndResetCarrySecrets()
    {
        foreach (var type in Enum.GetValues<EmailType>())
            type.TemplateName().Should().MatchRegex("^[a-z-]+$");
        Enum.GetValues<EmailType>().Where(t => t.ContainsSecret())
            .Should().BeEquivalentTo(new[] { EmailType.VerificationCode, EmailType.PasswordReset });
    }

    [Theory]
    [InlineData("ana@ex.com", "a***@ex.com")]
    [InlineData(" Bia.Souza@empresa.com.br ", "B***@empresa.com.br")]
    [InlineData("sem-arroba", "***")]
    [InlineData(null, "***")]
    public void EmailMask_ShouldKeepOnlyTheFirstLetterAndTheDomain(string? email, string expected) =>
        EmailMask.Mask(email).Should().Be(expected);
}
