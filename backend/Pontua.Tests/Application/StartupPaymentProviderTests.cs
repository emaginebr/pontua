using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Pontua.Application;
using Pontua.Infra.AppServices;
using Pontua.Infra.Interfaces.AppServices;

namespace Pontua.Tests.Application;

/// <summary>
/// Escolha do provedor de pagamento na subida (005, R-09, US5 / T032): <c>Mode</c> por configuração, Production recusa
/// o simulado e configuração do Asaas incompleta ou com chave de outro ambiente — sempre sem mostrar os valores.
/// </summary>
public class StartupPaymentProviderTests
{
    private const string SANDBOX_KEY = "$aact_hmlg_SANDBOXSECRET";
    private const string PRODUCTION_KEY = "$aact_prod_PRODSECRET";
    private const string WEBHOOK_TOKEN = "WEBHOOKSECRET";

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
            // 007: Production exige a MailerSend; estes testes tratam só do pagamento.
            ["Email:Provider"] = "mailersend",
            ["MailerSend:ApiToken"] = "mlsn.unit-tests-token",
            ["MailerSend:FromEmail"] = "nao-responda@pontua.site"
        };
        foreach (var (key, value) in extra)
            settings[key] = value;

        var services = new ServiceCollection();
        services.AddLogging();
        services.ConfigurePontua(new ConfigurationBuilder().AddInMemoryCollection(settings).Build(), new HostEnvironment(environment));
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private static IPaymentGatewayAppService Gateway(ServiceProvider provider) =>
        provider.CreateScope().ServiceProvider.GetRequiredService<IPaymentGatewayAppService>();

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    [InlineData("Docker")]
    public void NonProduction_WithoutConfiguration_ShouldUseTheSimulatedProvider(string environment)
    {
        using var provider = Build(environment, new Dictionary<string, string?>());

        var gateway = Gateway(provider);
        gateway.Should().BeOfType<SimulatedPaymentGatewayAppService>();
        gateway.Mode.Should().Be("simulated");
    }

    [Theory]
    [InlineData("Sandbox", SANDBOX_KEY, "sandbox")]
    [InlineData("Production", PRODUCTION_KEY, "production")]
    public void Asaas_ShouldReportTheModeOfTheEnvironment(string asaasEnvironment, string key, string mode)
    {
        using var provider = Build("Production", new Dictionary<string, string?>
        {
            ["Payment:Provider"] = "asaas",
            ["Asaas:Environment"] = asaasEnvironment,
            ["Asaas:ApiKey"] = key,
            ["Asaas:WebhookToken"] = WEBHOOK_TOKEN
        });

        var gateway = Gateway(provider);
        gateway.Should().BeOfType<AsaasPaymentGatewayAppService>();
        gateway.Mode.Should().Be(mode);
        provider.GetRequiredService<IHttpClientFactory>().CreateClient(AsaasAppService.HTTP_CLIENT_NAME)
            .DefaultRequestHeaders.UserAgent.ToString().Should().Be("Pontua");
    }

    [Theory]
    [InlineData(null, "obrigatório em Production")]
    [InlineData("simulated", "não é permitido em Production")]
    public void Production_ShouldRefuseSimulatedOrMissingProvider(string? providerName, string expected)
    {
        var act = () => Build("Production", new Dictionary<string, string?> { ["Payment:Provider"] = providerName });

        act.Should().Throw<InvalidOperationException>().WithMessage($"*{expected}*");
    }

    [Fact]
    public void Production_WithoutKeyOrToken_ShouldFail()
    {
        var act = () => Build("Production", new Dictionary<string, string?> { ["Payment:Provider"] = "asaas" });

        act.Should().Throw<InvalidOperationException>()
            .Which.Message.Should().Contain("Asaas:ApiKey").And.Contain("Asaas:WebhookToken");
    }

    [Fact]
    public void ProductionKeyWithSandbox_ShouldFail_WithoutShowingTheKeyOrToken()
    {
        var act = () => Build("Production", new Dictionary<string, string?>
        {
            ["Payment:Provider"] = "asaas",
            ["Asaas:Environment"] = "Sandbox",
            ["Asaas:ApiKey"] = PRODUCTION_KEY,
            ["Asaas:WebhookToken"] = WEBHOOK_TOKEN
        });

        var message = act.Should().Throw<InvalidOperationException>().Which.Message;
        message.Should().Contain("chave de Produção").And.NotContain(PRODUCTION_KEY).And.NotContain("SECRET");
    }

    [Fact]
    public void UnknownProvider_ShouldFailEverywhere()
    {
        var act = () => Build("Development", new Dictionary<string, string?> { ["Payment:Provider"] = "paypal" });

        act.Should().Throw<InvalidOperationException>().WithMessage("*Payment:Provider inválido*");
    }

    [Fact]
    public void Simulated_ShouldNotRequireAsaasConfiguration_OutsideProduction()
    {
        using var provider = Build("Development", new Dictionary<string, string?>
        {
            ["Payment:Provider"] = "simulated",
            ["Asaas:ApiKey"] = PRODUCTION_KEY // ignorada com o simulado
        });

        Gateway(provider).Mode.Should().Be("simulated");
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
