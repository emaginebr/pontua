using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Pontua.Application;
using Pontua.Infra.AppServices;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Infra.Workers;

namespace Pontua.Tests.Application;

/// <summary>
/// Escolha do provedor de email na subida (007, R-02 / T006): <c>log</c> por padrão fora de Production, Production exige
/// <c>mailersend</c> com token e remetente — mensagens que nomeiam o item, nunca o valor — e dispatcher desligável.
/// </summary>
public class StartupEmailProviderTests
{
    private const string TOKEN = "mlsn.SECRETTOKEN123";

    private static ServiceProvider Build(string environment, IDictionary<string, string?> extra)
    {
        var settings = new Dictionary<string, string?>
        {
            [$"ConnectionStrings:{Startup.CONNECTION_STRING_NAME}"] = "Host=localhost;Database=pontua_unit;Username=x;Password=x",
            ["Jwt:Secret"] = "unit-tests-only-secret-with-at-least-32-bytes",
            ["Jwt:Issuer"] = "pontua",
            ["Jwt:Audience"] = "pontua",
            ["App:FrontendBaseUrl"] = "http://localhost:5173",
            ["Cors:AllowedOrigins:0"] = "https://pontua.site",
            ["Payment:Provider"] = "asaas",
            ["Asaas:ApiKey"] = "$aact_hmlg_X",
            ["Asaas:WebhookToken"] = "W"
        };
        foreach (var (key, value) in extra)
            settings[key] = value;

        var services = new ServiceCollection();
        services.AddLogging();
        services.ConfigurePontua(new ConfigurationBuilder().AddInMemoryCollection(settings).Build(), new HostEnvironment(environment));
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private static IEmailAppService Email(ServiceProvider provider) =>
        provider.CreateScope().ServiceProvider.GetRequiredService<IEmailAppService>();

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    [InlineData("Docker")]
    public void NonProduction_WithoutConfiguration_ShouldUseTheLogProvider(string environment)
    {
        using var provider = Build(environment, new Dictionary<string, string?>());

        var email = Email(provider);
        email.Should().BeOfType<LogEmailAppService>();
        email.Provider.Should().Be("log");
    }

    [Fact]
    public void MailerSend_ShouldRegisterTheHttpClientAndTheAdapter()
    {
        using var provider = Build("Production", new Dictionary<string, string?>
        {
            ["Email:Provider"] = "MailerSend",
            ["MailerSend:ApiToken"] = TOKEN,
            ["MailerSend:FromEmail"] = "nao-responda@pontua.site"
        });

        Email(provider).Should().BeOfType<MailerSendEmailAppService>();
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(MailerSendAppService.HTTP_CLIENT_NAME);
        client.BaseAddress!.ToString().Should().Be("https://api.mailersend.com/v1/");
        client.Timeout.Should().Be(TimeSpan.FromSeconds(30));
        client.DefaultRequestHeaders.Authorization.Should().BeNull("o token vai por requisição");
    }

    [Theory]
    [InlineData(null, "obrigatório em Production")]
    [InlineData("log", "não é permitido em Production")]
    public void Production_ShouldRefuseLogOrMissingProvider(string? providerName, string expected)
    {
        var act = () => Build("Production", new Dictionary<string, string?> { ["Email:Provider"] = providerName });

        act.Should().Throw<InvalidOperationException>().WithMessage($"*{expected}*");
    }

    [Fact]
    public void MailerSend_WithoutTokenOrSender_ShouldFail()
    {
        var act = () => Build("Production", new Dictionary<string, string?> { ["Email:Provider"] = "mailersend" });

        act.Should().Throw<InvalidOperationException>()
            .Which.Message.Should().Contain("MailerSend:ApiToken").And.Contain("MailerSend:FromEmail");
    }

    [Fact]
    public void MailerSend_InvalidSettings_ShouldFail_WithoutShowingTheValues()
    {
        var act = () => Build("Development", new Dictionary<string, string?>
        {
            ["Email:Provider"] = "mailersend",
            ["MailerSend:ApiToken"] = TOKEN,
            ["MailerSend:FromEmail"] = "sem-arroba",
            ["MailerSend:ApiUrl"] = "http://insecure.example"
        });

        var message = act.Should().Throw<InvalidOperationException>().Which.Message;
        message.Should().Contain("FromEmail não é um email válido").And.Contain("HTTPS")
            .And.NotContain(TOKEN).And.NotContain("sem-arroba").And.NotContain("insecure.example");
    }

    [Fact]
    public void UnknownProvider_ShouldFailEverywhere()
    {
        var act = () => Build("Development", new Dictionary<string, string?> { ["Email:Provider"] = "smtp" });

        act.Should().Throw<InvalidOperationException>().WithMessage("*Email:Provider inválido*");
    }

    [Fact]
    public void Log_ShouldNotRequireMailerSendConfiguration()
    {
        using var provider = Build("Development", new Dictionary<string, string?>
        {
            ["Email:Provider"] = "log",
            ["MailerSend:ApiUrl"] = "http://ignored"
        });

        Email(provider).Provider.Should().Be("log");
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public void Dispatcher_ShouldBeRegisteredUnlessDisabled(string? enabled, bool expected)
    {
        using var provider = Build("Testing", new Dictionary<string, string?> { ["Email:DispatcherEnabled"] = enabled });

        provider.GetServices<IHostedService>().OfType<EmailDispatcherService>().Any().Should().Be(expected);
        provider.GetRequiredService<IEmailDispatchSignal>().Should().BeSameAs(provider.GetRequiredService<IEmailDispatchSignal>());
    }

    private sealed class HostEnvironment : IHostEnvironment
    {
        public HostEnvironment(string name) => EnvironmentName = name;
        public string EnvironmentName { get; set; }
        public string ApplicationName { get; set; } = "Pontua.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
