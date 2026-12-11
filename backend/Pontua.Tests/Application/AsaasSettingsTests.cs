using FluentAssertions;
using Pontua.DTO.Settings;

namespace Pontua.Tests.Application;

/// <summary><see cref="AsaasSettings"/> (skill dotnet-asaas, FR-020): ambiente, URL e validação sem expor valores.</summary>
public class AsaasSettingsTests
{
    private const string SANDBOX_KEY = "$aact_hmlg_SANDBOXSECRET";
    private const string PRODUCTION_KEY = "$aact_prod_PRODSECRET";

    [Fact]
    public void Defaults_ShouldBeSandboxWithPontuaUserAgentAnd30Seconds()
    {
        var settings = new AsaasSettings();

        settings.Environment.Should().Be(AsaasEnvironment.Sandbox);
        settings.ResolveApiUrl().Should().Be("https://api-sandbox.asaas.com/v3/");
        settings.UserAgent.Should().Be("Pontua");
        settings.TimeoutSeconds.Should().Be(30);
    }

    [Theory]
    [InlineData(AsaasEnvironment.Production, null, "https://api.asaas.com/v3/")]
    [InlineData(AsaasEnvironment.Sandbox, "https://proxy.local/v3", "https://proxy.local/v3/")]
    public void ResolveApiUrl_ShouldFollowEnvironmentOrOverride(AsaasEnvironment environment, string? apiUrl, string expected) =>
        new AsaasSettings { Environment = environment, ApiUrl = apiUrl }.ResolveApiUrl().Should().Be(expected);

    [Fact]
    public void Validate_ShouldPass_WithSandboxKeyAndToken() =>
        new AsaasSettings { ApiKey = SANDBOX_KEY, WebhookToken = "token" }.Validate().Should().BeEmpty();

    [Theory]
    [InlineData(AsaasEnvironment.Production, SANDBOX_KEY, "chave de Sandbox")]
    [InlineData(AsaasEnvironment.Sandbox, PRODUCTION_KEY, "chave de Produção")]
    public void Validate_ShouldRefuseKeyFromTheOtherEnvironment_WithoutShowingIt(AsaasEnvironment environment, string key, string expected)
    {
        var errors = new AsaasSettings { Environment = environment, ApiKey = key, WebhookToken = "token" }.Validate();

        errors.Should().ContainSingle(e => e.Contains(expected));
        string.Join(" ", errors).Should().NotContain(key).And.NotContain("SECRET");
    }

    [Fact]
    public void Validate_WithoutKey_ShouldPass_BecausePaymentIsDisabled()
    {
        var settings = new AsaasSettings();

        settings.IsEnabled.Should().BeFalse();
        settings.Validate().Should().BeEmpty("sem chave = pagamento desligado (008, R-07)");
    }

    [Fact]
    public void Validate_WithKeyButNoToken_ShouldRequireTheWebhookToken()
    {
        var settings = new AsaasSettings { ApiKey = SANDBOX_KEY };

        settings.IsEnabled.Should().BeTrue();
        var errors = settings.Validate();
        errors.Should().ContainSingle(e => e.Contains("Asaas:WebhookToken"));
        string.Join(" ", errors).Should().NotContain(SANDBOX_KEY);
    }

    [Theory]
    [InlineData(AsaasEnvironment.Production, SANDBOX_KEY)]
    [InlineData(AsaasEnvironment.Sandbox, PRODUCTION_KEY)]
    public void Validate_WithKeyFromTheOtherEnvironment_ShouldStillFail_EvenWithoutToken(AsaasEnvironment environment, string key) =>
        new AsaasSettings { Environment = environment, ApiKey = key }.Validate().Should().HaveCount(2);

    [Fact]
    public void Validate_ShouldRequireHttps() =>
        new AsaasSettings { ApiKey = SANDBOX_KEY, WebhookToken = "t", ApiUrl = "http://inseguro/v3" }.Validate()
            .Should().ContainSingle(e => e.Contains("HTTPS"));
}
