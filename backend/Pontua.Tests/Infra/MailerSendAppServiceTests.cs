using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Moq;
using Pontua.DTO.Email;
using Pontua.DTO.MailerSend;
using Pontua.DTO.Settings;
using Pontua.Infra.AppServices;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Tests.Support;

namespace Pontua.Tests.Infra;

/// <summary>
/// Cliente da MailerSend com <see cref="HttpMessageHandler"/> falso (skill dotnet-mailersend › Testes; 007 T006):
/// 202 + <c>x-message-id</c>, JSON snake_case, 401/403/422 permanentes, 429/5xx/timeout transitórios e nada sensível
/// (token, destinatário, assunto, corpo) em log ou na mensagem de erro.
/// </summary>
public class MailerSendAppServiceTests
{
    private const string TOKEN = "mlsn.SECRETTOKEN0000000000";
    private const string RECIPIENT = "ana.silva@cliente.com.br";
    private const string SUBJECT = "Seu código: 482913";
    private const string CODE = "482913";

    private readonly FakeHttpHandler _handler = new();
    private readonly ListLogger<MailerSendAppService> _logger = new();

    private MailerSendAppService CreateSut(MailerSendSettings? settings = null)
    {
        settings ??= new MailerSendSettings { ApiToken = TOKEN, FromEmail = "nao-responda@pontua.site", FromName = "Pontua" };
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(MailerSendAppService.HTTP_CLIENT_NAME))
            .Returns(() => new HttpClient(_handler, disposeHandler: false) { BaseAddress = new Uri(settings.ResolveApiUrl()) });
        return new MailerSendAppService(factory.Object, Options.Create(settings), _logger);
    }

    private static MailerSendEmailInfo Email() => new()
    {
        To = new() { new MailerSendRecipientInfo { Email = RECIPIENT, Name = "Ana" } },
        Subject = SUBJECT,
        Html = $"<p>Código {CODE}</p>",
        Text = $"Código {CODE}",
        ReplyTo = new MailerSendRecipientInfo { Email = "suporte@pontua.site" },
        Tags = new() { "email-verification-code" }
    };

    private static HttpResponseMessage Accepted(string messageId, string? json = null, Action<HttpResponseMessage>? configure = null)
    {
        var response = new HttpResponseMessage(HttpStatusCode.Accepted)
        {
            Content = json == null
                ? new StringContent(string.Empty, Encoding.UTF8, "text/plain")
                : new StringContent(json, Encoding.UTF8, "application/json")
        };
        if (messageId.Length > 0)
            response.Headers.Add("x-message-id", messageId);
        configure?.Invoke(response);
        return response;
    }

    private static HttpResponseMessage Error(HttpStatusCode status, string json, Action<HttpResponseMessage>? configure = null)
    {
        var response = FakeHttpHandler.Json(status, json);
        configure?.Invoke(response);
        return response;
    }

    private void AssertNothingSensitiveLogged(string? extra = null)
    {
        var all = _logger.All + (extra ?? string.Empty);
        all.Should().NotContain(TOKEN).And.NotContain("SECRETTOKEN").And.NotContain(RECIPIENT)
            .And.NotContain(CODE).And.NotContain(SUBJECT);
    }

    [Fact]
    public async Task SendAsync_202_ShouldPostSnakeCaseWithBearerAndReadMessageId()
    {
        _handler.Default = _ => Accepted("msg_123", configure: r => r.Headers.Add("x-apiquota-remaining", "97"));

        var result = await CreateSut().SendAsync(Email());

        result.MessageId.Should().Be("msg_123");
        result.QuotaRemaining.Should().Be(97);
        result.Paused.Should().BeFalse();
        var request = _handler.Requests.Single();
        request.Method.Should().Be(HttpMethod.Post);
        request.Uri.ToString().Should().Be("https://api.mailersend.com/v1/email");
        request.Headers["Authorization"].Should().Be($"Bearer {TOKEN}");

        using var json = JsonDocument.Parse(request.Body!);
        var root = json.RootElement;
        root.GetProperty("from").GetProperty("email").GetString().Should().Be("nao-responda@pontua.site", "remetente padrão");
        root.GetProperty("from").GetProperty("name").GetString().Should().Be("Pontua");
        root.GetProperty("to")[0].GetProperty("email").GetString().Should().Be(RECIPIENT);
        root.GetProperty("reply_to").GetProperty("email").GetString().Should().Be("suporte@pontua.site", "snake_case");
        root.GetProperty("tags")[0].GetString().Should().Be("email-verification-code");
        root.TryGetProperty("settings", out _).Should().BeFalse("nulos são omitidos");
        root.TryGetProperty("replyTo", out _).Should().BeFalse();
        AssertNothingSensitiveLogged();
    }

    [Fact]
    public async Task SendAsync_202WithWarnings_ShouldReportSuppressionWithoutLoggingTheAddress()
    {
        _handler.Default = _ => Accepted(string.Empty, """
            { "message": "There are some warnings for your request.",
              "warnings": [ { "type": "ALL_SUPPRESSED", "warning": "suppressed",
                              "recipients": [ { "email": "ana.silva@cliente.com.br", "reasons": ["hard_bounced"] } ] } ] }
            """, r => r.Headers.Add("x-send-paused", "true"));

        var result = await CreateSut().SendAsync(Email());

        result.AllSuppressed.Should().BeTrue();
        result.SuppressedCount.Should().Be(1);
        result.MessageId.Should().BeNull();
        result.Paused.Should().BeTrue();
        AssertNothingSensitiveLogged();
    }

    [Fact]
    public async Task SendAsync_WithoutToken_ShouldThrowWithoutCallingTheApi()
    {
        var act = () => CreateSut(new MailerSendSettings { ApiToken = " ", FromEmail = "a@b.com" }).SendAsync(Email());

        (await act.Should().ThrowAsync<MailerSendException>()).Which.IsTransient.Should().BeFalse();
        _handler.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, """{ "message": "Unauthenticated." }""")]
    [InlineData(HttpStatusCode.Forbidden, """{ "message": "This action is unauthorized. #MS40301" }""")]
    [InlineData((HttpStatusCode)422, """{ "message": "The to.0.email must be a valid email address.", "errors": { "to.0.email": ["ana.silva@cliente.com.br is invalid #MS42201"] } }""")]
    public async Task SendAsync_PermanentErrors_ShouldNotBeTransient_NorLeakTheProviderText(HttpStatusCode status, string body)
    {
        _handler.Default = _ => Error(status, body);

        var act = () => CreateSut().SendAsync(Email());

        var exception = (await act.Should().ThrowAsync<MailerSendException>()).Which;
        exception.StatusCode.Should().Be(status);
        exception.IsTransient.Should().BeFalse();
        exception.Message.Should().NotContain(RECIPIENT).And.NotContain(TOKEN);
        if ((int)status == 422)
            exception.ErrorFields.Should().Contain("to.0.email");
        AssertNothingSensitiveLogged(exception.Message);
    }

    [Fact]
    public async Task SendAsync_429RateLimit_ShouldBeTransientWithRetryAfter()
    {
        _handler.Default = _ => Error((HttpStatusCode)429, """{ "message": "Too Many Attempts. #MS42903" }""",
            r => r.Headers.Add("retry-after", "42"));

        var act = () => CreateSut().SendAsync(Email());

        var exception = (await act.Should().ThrowAsync<MailerSendException>()).Which;
        exception.IsTransient.Should().BeTrue();
        exception.RetryAfterSeconds.Should().Be(42);
        exception.Message.Should().Contain("por minuto");
    }

    [Fact]
    public async Task SendAsync_429DailyQuota_ShouldSaySo()
    {
        _handler.Default = _ => Error((HttpStatusCode)429, """{ "message": "Daily request quota exceeded. #MS42901" }""");

        var act = () => CreateSut().SendAsync(Email());

        (await act.Should().ThrowAsync<MailerSendException>()).Which.Message.Should().Contain("cota diária");
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.RequestTimeout)]
    public async Task SendAsync_ServerErrors_ShouldBeTransient(HttpStatusCode status)
    {
        _handler.Default = _ => Error(status, "{}");

        var act = () => CreateSut().SendAsync(Email());

        (await act.Should().ThrowAsync<MailerSendException>()).Which.IsTransient.Should().BeTrue();
    }

    [Fact]
    public async Task SendAsync_Timeout_ShouldBeTransient_AndNotLogTheUrl()
    {
        _handler.Throw(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout"));

        var act = () => CreateSut().SendAsync(Email());

        var exception = (await act.Should().ThrowAsync<MailerSendException>()).Which;
        exception.IsTransient.Should().BeTrue();
        exception.StatusCode.Should().BeNull();
        exception.Message.Should().Contain("timeout");
        AssertNothingSensitiveLogged();
    }

    // ---------- Porta IEmailAppService (MailerSendEmailAppService) ----------

    private static EmailMessageInfo Rendered() => new()
    {
        ToEmail = RECIPIENT,
        ToName = "Ana <Admin>",
        Subject = SUBJECT,
        Html = $"<p>{CODE}</p>",
        Text = CODE,
        Template = "email-verification-code",
        ContainsSecret = true
    };

    [Fact]
    public async Task EmailAppService_ShouldSendRenderedMessage_WithTagAndWithoutClickTracking()
    {
        _handler.Default = _ => Accepted("msg_9");
        var sut = new MailerSendEmailAppService(CreateSut());

        var result = await sut.SendAsync(Rendered());

        result.ProviderMessageId.Should().Be("msg_9");
        sut.Provider.Should().Be("mailersend");
        using var json = JsonDocument.Parse(_handler.Requests.Single().Body!);
        json.RootElement.GetProperty("to")[0].GetProperty("name").GetString().Should().Be("Ana Admin", "a MailerSend recusa < e >");
        json.RootElement.GetProperty("subject").GetString().Should().Be(SUBJECT);
        json.RootElement.GetProperty("text").GetString().Should().Be(CODE);
        json.RootElement.GetProperty("tags")[0].GetString().Should().Be("email-verification-code");
        json.RootElement.GetProperty("settings").GetProperty("track_clicks").GetBoolean().Should().BeFalse();
    }

    [Theory]
    [InlineData(401, false, "http_401")]
    [InlineData(403, false, "http_403")]
    [InlineData(422, false, "http_422")]
    [InlineData(429, true, "http_429")]
    [InlineData(503, true, "http_503")]
    public async Task EmailAppService_ShouldMapStatusToDeliveryException(int status, bool transient, string code)
    {
        _handler.Default = _ => Error((HttpStatusCode)status, "{}");

        var act = () => new MailerSendEmailAppService(CreateSut()).SendAsync(Rendered());

        var exception = (await act.Should().ThrowAsync<EmailDeliveryException>()).Which;
        exception.IsTransient.Should().Be(transient);
        exception.ErrorCode.Should().Be(code);
    }

    [Fact]
    public async Task EmailAppService_AllSuppressed_ShouldBeAPermanentFailure()
    {
        _handler.Default = _ => Accepted(string.Empty, """{ "warnings": [ { "type": "ALL_SUPPRESSED", "recipients": [ { "email": "x@y.com" } ] } ] }""");

        var act = () => new MailerSendEmailAppService(CreateSut()).SendAsync(Rendered());

        var exception = (await act.Should().ThrowAsync<EmailDeliveryException>()).Which;
        exception.ErrorCode.Should().Be("all_suppressed");
        exception.IsTransient.Should().BeFalse();
    }

    [Fact]
    public async Task EmailAppService_Timeout_ShouldBeTransientUnavailable()
    {
        _handler.Throw(new HttpRequestException("connection refused api.mailersend.com"));

        var act = () => new MailerSendEmailAppService(CreateSut()).SendAsync(Rendered());

        var exception = (await act.Should().ThrowAsync<EmailDeliveryException>()).Which;
        exception.ErrorCode.Should().Be("unavailable");
        exception.IsTransient.Should().BeTrue();
    }

    // ---------- Provedor "log" ----------

    [Fact]
    public async Task LogProvider_OutsideDevelopment_ShouldMaskRecipientAndNeverLogTheContent()
    {
        var logger = new ListLogger<LogEmailAppService>();
        var sut = new LogEmailAppService(logger, showContentInLog: false);

        await sut.SendAsync(Rendered());

        sut.Provider.Should().Be("log");
        sut.LastMessage!.Text.Should().Be(CODE, "a mensagem fica em memória para os testes");
        logger.All.Should().Contain("a***@cliente.com.br").And.Contain("email-verification-code")
            .And.NotContain(RECIPIENT).And.NotContain($"<p>{CODE}</p>");
        logger.All.Should().NotContain(CODE).And.NotContain(SUBJECT, "o log registra o tipo, nunca o assunto");
    }

    [Fact]
    public async Task LogProvider_InDevelopment_ShouldShowTheTextToTestLocally()
    {
        var logger = new ListLogger<LogEmailAppService>();
        var sut = new LogEmailAppService(logger, showContentInLog: true);

        await sut.SendAsync(Rendered());

        logger.All.Should().Contain(CODE).And.NotContain(RECIPIENT);
    }

    [Fact]
    public async Task LogProvider_ShouldKeepOnlyTheLastMessages()
    {
        var sut = new LogEmailAppService(new ListLogger<LogEmailAppService>(), showContentInLog: false);

        for (var i = 0; i < LogEmailAppService.MAX_KEPT_MESSAGES + 5; i++)
            await sut.SendAsync(new EmailMessageInfo { ToEmail = $"u{i}@ex.com", Subject = $"s{i}" });

        sut.Messages.Should().HaveCount(LogEmailAppService.MAX_KEPT_MESSAGES);
        sut.LastMessage!.Subject.Should().Be($"s{LogEmailAppService.MAX_KEPT_MESSAGES + 4}");
    }
}
