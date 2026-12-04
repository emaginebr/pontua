using System.Collections.Concurrent;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Pontua.Application;
using Pontua.Domain.Enums;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.DTO.Email;
using Pontua.DTO.Settings;
using Pontua.Infra.Context;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Infra.Interfaces.Repository;
using Pontua.Infra.Workers;
using Pontua.Tests.Integration;
using Pontua.Tests.Support;

namespace Pontua.Tests.Infra;

/// <summary>
/// Dispatcher do outbox (007, R-03 / T009) com repositório falso: entrega, backoff 1/5/15/60 min, 5 tentativas,
/// erro permanente, <c>Retry-After</c> e renderizador ausente (T007 pendente).
/// </summary>
public class EmailDispatcherServiceTests
{
    private static readonly DateTime NOW = new(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IEmailMessageRepository<EmailMessage>> _repository = new();
    private readonly Mock<IEmailAppService> _email = new();
    private readonly Mock<IEmailTemplateRenderer> _renderer = new();
    private readonly ListLogger<EmailDispatcherService> _logger = new();
    private readonly List<EmailMessage> _due = new();

    public EmailDispatcherServiceTests()
    {
        _repository.Setup(r => r.ClaimDueAsync(NOW, NOW.Add(EmailDispatcherService.LEASE_DURATION), 20, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _due.ToList());
        _renderer.Setup(r => r.Render(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, string>>()))
            .Returns((string template, string recipientEmail, IReadOnlyDictionary<string, string> values) => new EmailContentInfo
            {
                Subject = template, Html = "<p>" + string.Join(",", values.Values) + "</p>", Text = string.Join(",", values.Values)
            });
    }

    private EmailDispatcherService Sut(bool withRenderer = true)
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => _repository.Object);
        services.AddScoped(_ => _email.Object);
        if (withRenderer)
            services.AddSingleton(_renderer.Object);
        var provider = services.BuildServiceProvider();
        var clock = new Mock<IClock>();
        clock.Setup(c => c.UtcNow).Returns(NOW);
        return new EmailDispatcherService(provider.GetRequiredService<IServiceScopeFactory>(), Mock.Of<IEmailDispatchSignal>(),
            clock.Object, Options.Create(new EmailSettings()), _logger);
    }

    private EmailMessage Due(int attempts = 1, EmailType type = EmailType.Invitation)
    {
        var message = new EmailMessage
        {
            EmailMessageId = 100 + _due.Count,
            Type = type,
            ToEmail = "bia@ex.com",
            ToName = "Bia",
            Payload = JsonSerializer.Serialize(new Dictionary<string, string> { ["companyName"] = "Padaria" }),
            Status = EmailStatus.Sending,
            Attempts = attempts // já incrementado pela reserva
        };
        _due.Add(message);
        return message;
    }

    [Fact]
    public async Task Dispatch_ShouldRenderTheTemplateOfTheType_SendAndMarkSent()
    {
        var message = Due();
        EmailMessageInfo? sent = null;
        _email.Setup(e => e.SendAsync(It.IsAny<EmailMessageInfo>(), It.IsAny<CancellationToken>()))
            .Callback((EmailMessageInfo m, CancellationToken _) => sent = m)
            .ReturnsAsync(new EmailSendResult { ProviderMessageId = "msg_1" });

        var count = await Sut().DispatchOnceAsync();

        count.Should().Be(1);
        _renderer.Verify(r => r.Render("invitation", It.IsAny<string>(), It.Is<IReadOnlyDictionary<string, string>>(v => v["companyName"] == "Padaria")));
        sent!.ToEmail.Should().Be("bia@ex.com");
        sent.Template.Should().Be("invitation");
        sent.Text.Should().Be("Padaria");
        _repository.Verify(r => r.MarkSentAsync(message.EmailMessageId, "msg_1", NOW, It.IsAny<CancellationToken>()));
        _logger.All.Should().NotContain("bia@ex.com").And.NotContain("Padaria");
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 5)]
    [InlineData(3, 15)]
    [InlineData(4, 60)]
    public async Task Dispatch_TransientError_ShouldRescheduleWithBackoff(int attempt, int minutes)
    {
        var message = Due(attempt);
        _email.Setup(e => e.SendAsync(It.IsAny<EmailMessageInfo>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EmailDeliveryException("http_503", isTransient: true));

        await Sut().DispatchOnceAsync();

        _repository.Verify(r => r.MarkRetryAsync(message.EmailMessageId, NOW.AddMinutes(minutes), "http_503", It.IsAny<CancellationToken>()));
        _repository.Verify(r => r.MarkFailedAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Dispatch_TransientErrorOnTheFifthAttempt_ShouldFail()
    {
        var message = Due(EmailMessage.MAX_ATTEMPTS);
        _email.Setup(e => e.SendAsync(It.IsAny<EmailMessageInfo>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EmailDeliveryException("timeout", isTransient: true));

        await Sut().DispatchOnceAsync();

        _repository.Verify(r => r.MarkFailedAsync(message.EmailMessageId, "timeout", It.IsAny<CancellationToken>()));
        _repository.Verify(r => r.MarkRetryAsync(It.IsAny<long>(), It.IsAny<DateTime>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("http_401")]
    [InlineData("http_422")]
    [InlineData("all_suppressed")]
    public async Task Dispatch_PermanentError_ShouldFailRightAway(string code)
    {
        var message = Due(1);
        _email.Setup(e => e.SendAsync(It.IsAny<EmailMessageInfo>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EmailDeliveryException(code, isTransient: false));

        await Sut().DispatchOnceAsync();

        _repository.Verify(r => r.MarkFailedAsync(message.EmailMessageId, code, It.IsAny<CancellationToken>()));
    }

    [Fact]
    public async Task Dispatch_RetryAfterLongerThanBackoff_ShouldBeRespected()
    {
        var message = Due(1);
        _email.Setup(e => e.SendAsync(It.IsAny<EmailMessageInfo>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EmailDeliveryException("http_429", isTransient: true, retryAfterSeconds: 600));

        await Sut().DispatchOnceAsync();

        _repository.Verify(r => r.MarkRetryAsync(message.EmailMessageId, NOW.AddMinutes(10), "http_429", It.IsAny<CancellationToken>()));
    }

    [Fact]
    public async Task Dispatch_TemplateError_ShouldFailWithoutCallingTheProvider()
    {
        var message = Due(1);
        _renderer.Setup(r => r.Render(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, string>>()))
            .Throws(new InvalidOperationException("Placeholder {{inviterName}} sem valor."));

        await Sut().DispatchOnceAsync();

        _repository.Verify(r => r.MarkFailedAsync(message.EmailMessageId, "template_error", It.IsAny<CancellationToken>()));
        _email.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Dispatch_WithoutRenderer_ShouldNotClaimAnything()
    {
        Due();

        var count = await Sut(withRenderer: false).DispatchOnceAsync();

        count.Should().Be(0);
        _repository.VerifyNoOtherCalls();
    }

    [Fact]
    public void NextDelay_ShouldFollowTheBackoffTable() =>
        Enumerable.Range(1, 6).Select(a => EmailDispatcherService.NextDelay(a).TotalMinutes)
            .Should().Equal(1, 5, 15, 60, 60, 60);
}

/// <summary>
/// Outbox contra PostgreSQL real (<c>PONTUA_TEST_DB</c>, 007 T009): duas instâncias do dispatcher varrendo ao mesmo
/// tempo nunca enviam a mesma mensagem (<c>FOR UPDATE SKIP LOCKED</c>); reserva vencida volta a ser elegível; dedupe
/// por <c>ON CONFLICT</c> não aborta a transação.
/// </summary>
[Trait("Category", "Integration")]
public sealed class EmailDispatcherIntegrationTests : IAsyncLifetime
{
    private ServiceProvider? _provider;
    private readonly RecordingEmailAppService _sent = new();

    public async Task InitializeAsync()
    {
        var connectionString = IntegrationFactAttribute.ConnectionString;
        if (string.IsNullOrWhiteSpace(connectionString))
            return;

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"ConnectionStrings:{Startup.CONNECTION_STRING_NAME}"] = connectionString,
                ["Jwt:Secret"] = "integration-tests-only-secret-with-at-least-32-bytes",
                ["App:FrontendBaseUrl"] = "http://localhost:5173",
                ["Email:DispatcherEnabled"] = "false",
                ["Email:DispatcherBatchSize"] = "7"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.ConfigurePontua(configuration, new TestHostEnvironment());
        services.AddSingleton<IEmailTemplateRenderer, JsonRenderer>();
        services.AddSingleton<IEmailAppService>(_sent);
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PontuaContext>().Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (_provider != null)
            await _provider.DisposeAsync();
    }

    private EmailDispatcherService NewDispatcher() => ActivatorUtilities.CreateInstance<EmailDispatcherService>(_provider!);

    private async Task<List<long>> InsertAsync(string marker, int count, EmailStatus status = EmailStatus.Pending,
        TimeSpan? nextAttemptOffset = null, int attempts = 0)
    {
        using var scope = _provider!.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IEmailMessageRepository<EmailMessage>>();
        var now = DateTime.UtcNow;
        var ids = new List<long>();
        for (var i = 0; i < count; i++)
        {
            var message = new EmailMessage
            {
                Type = EmailType.AccountCreated,
                ToEmail = $"{marker}-{i}@pontua.test",
                Payload = JsonSerializer.Serialize(new Dictionary<string, string> { ["marker"] = marker, ["n"] = i.ToString() }),
                Status = status,
                Attempts = attempts,
                NextAttemptAt = now.Add(nextAttemptOffset ?? TimeSpan.FromSeconds(-1)),
                CreatedAt = now
            };
            (await repository.TryInsertAsync(message)).Should().BeTrue();
            ids.Add(message.EmailMessageId);
        }

        return ids;
    }

    private async Task<List<EmailMessage>> LoadAsync(IEnumerable<long> ids)
    {
        using var scope = _provider!.CreateScope();
        var list = ids.ToList();
        return await scope.ServiceProvider.GetRequiredService<PontuaContext>().EmailMessages.AsNoTracking()
            .Where(m => list.Contains(m.EmailMessageId)).ToListAsync();
    }

    [IntegrationFact]
    public async Task TwoDispatchersAtTheSameTime_ShouldSendEveryMessageExactlyOnce()
    {
        var marker = Guid.NewGuid().ToString("N");
        var ids = await InsertAsync(marker, 40);
        var first = NewDispatcher();
        var second = NewDispatcher();

        async Task DrainAsync(EmailDispatcherService dispatcher)
        {
            while (await dispatcher.DispatchOnceAsync() > 0)
            {
            }
        }

        await Task.WhenAll(Task.Run(() => DrainAsync(first)), Task.Run(() => DrainAsync(second)));

        var mine = _sent.Texts.Where(t => t.Contains(marker)).ToList();
        mine.Should().HaveCount(40).And.OnlyHaveUniqueItems("nenhuma mensagem pode sair duas vezes");
        var rows = await LoadAsync(ids);
        rows.Should().OnlyContain(m => m.Status == EmailStatus.Sent && m.Attempts == 1 && m.SentAt != null && m.ProviderMessageId != null);
    }

    [IntegrationFact]
    public async Task StaleSendingLease_ShouldBeClaimedAgain_WhileAFreshLeaseIsSkipped()
    {
        var marker = Guid.NewGuid().ToString("N");
        var stale = await InsertAsync(marker, 1, EmailStatus.Sending, TimeSpan.FromMinutes(-1), attempts: 1);
        var fresh = await InsertAsync(marker, 1, EmailStatus.Sending, TimeSpan.FromMinutes(4), attempts: 1);

        while (await NewDispatcher().DispatchOnceAsync() > 0)
        {
        }

        var rows = (await LoadAsync(stale.Concat(fresh))).ToDictionary(m => m.EmailMessageId);
        rows[stale[0]].Status.Should().Be(EmailStatus.Sent);
        rows[stale[0]].Attempts.Should().Be(2);
        rows[fresh[0]].Status.Should().Be(EmailStatus.Sending, "outra réplica ainda está com a reserva");
    }

    [IntegrationFact]
    public async Task TransientFailure_ShouldGoBackToPendingWithBackoff()
    {
        var marker = Guid.NewGuid().ToString("N");
        var ids = await InsertAsync(marker, 1);
        _sent.FailFor = marker;

        while (await NewDispatcher().DispatchOnceAsync() > 0)
        {
        }

        var row = (await LoadAsync(ids)).Single();
        row.Status.Should().Be(EmailStatus.Pending);
        row.Attempts.Should().Be(1);
        row.LastError.Should().Be("http_503");
        row.NextAttemptAt.Should().BeCloseTo(DateTime.UtcNow.AddMinutes(1), TimeSpan.FromSeconds(30));
    }

    [IntegrationFact]
    public async Task DuplicateDedupeKey_ShouldNotAbortTheTransaction()
    {
        var key = $"test:{Guid.NewGuid():N}";
        using var scope = _provider!.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var repository = scope.ServiceProvider.GetRequiredService<IEmailMessageRepository<EmailMessage>>();
        var now = DateTime.UtcNow;
        EmailMessage New() => new()
        {
            Type = EmailType.AccountCreated, ToEmail = "dedupe@pontua.test", Payload = "{}", DedupeKey = key,
            NextAttemptAt = now.AddHours(1), CreatedAt = now
        };

        await unitOfWork.BeginTransactionAsync();
        (await repository.TryInsertAsync(New())).Should().BeTrue();
        (await repository.TryInsertAsync(New())).Should().BeFalse();
        (await repository.ExistsDedupeKeyAsync(key)).Should().BeTrue("a transação continua utilizável");
        await unitOfWork.CommitAsync();

        var context = scope.ServiceProvider.GetRequiredService<PontuaContext>();
        (await context.EmailMessages.CountAsync(m => m.DedupeKey == key)).Should().Be(1);
    }

    /// <summary>Renderizador de teste: o texto é o JSON dos valores (permite achar a mensagem pelo marcador).</summary>
    private sealed class JsonRenderer : IEmailTemplateRenderer
    {
        public EmailContentInfo Render(string template, string recipientEmail, IReadOnlyDictionary<string, string> values) => new()
        {
            Subject = template, Html = "<p>x</p>", Text = JsonSerializer.Serialize(values)
        };
    }

    private sealed class RecordingEmailAppService : IEmailAppService
    {
        public ConcurrentBag<string> Texts { get; } = new();
        public string? FailFor { get; set; }
        public string Provider => "log";

        public async Task<EmailSendResult> SendAsync(EmailMessageInfo message, CancellationToken cancellationToken = default)
        {
            await Task.Delay(5, cancellationToken); // força intercalação entre as instâncias
            if (FailFor != null && message.Text.Contains(FailFor))
                throw new EmailDeliveryException("http_503", isTransient: true);
            Texts.Add(message.Text);
            return new EmailSendResult { ProviderMessageId = Guid.NewGuid().ToString("N") };
        }
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "Pontua.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
