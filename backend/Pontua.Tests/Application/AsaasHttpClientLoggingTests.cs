using System.Collections.Concurrent;
using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Pontua.Application;
using Pontua.DTO.Asaas;
using Pontua.Infra.AppServices;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Tests.Support;

namespace Pontua.Tests.Application;

/// <summary>
/// SC-005: o CPF/CNPJ da busca de clientes (<c>GET customers?cpfCnpj=...</c>) não pode ir a nenhum log, em nenhum
/// nível. O <c>HttpClient</c> "Asaas" é montado pelo mesmo registro do Startup (<c>ConfigurePontua</c> →
/// <c>AddPontuaPayment</c>), trocando só o handler primário por um falso; um <see cref="ILoggerProvider"/> de teste em
/// <see cref="LogLevel.Trace"/> coleta mensagens, exceções e escopos de todas as categorias.
/// </summary>
public class AsaasHttpClientLoggingTests
{
    private const string CPF = "52998224725";
    private const string FORMATTED_CPF = "529.982.247-25";
    private const string SANDBOX_KEY = "$aact_hmlg_SANDBOXSECRET";
    private const string WEBHOOK_TOKEN = "WEBHOOKSECRET";

    private readonly CapturingLoggerProvider _logs = new();
    private readonly FakeHttpHandler _handler = new();

    private ServiceProvider BuildWithStartup()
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
            ["Asaas:Environment"] = "Sandbox",
            ["Asaas:ApiKey"] = SANDBOX_KEY,
            ["Asaas:WebhookToken"] = WEBHOOK_TOKEN
        };

        var services = new ServiceCollection();
        services.AddLogging(b => b.ClearProviders().SetMinimumLevel(LogLevel.Trace).AddProvider(_logs));
        services.ConfigurePontua(new ConfigurationBuilder().AddInMemoryCollection(settings).Build(), new HostEnvironment("Development"));
        // Só o transporte é trocado: loggers e demais configurações vêm do registro do Startup.
        services.AddHttpClient(AsaasAppService.HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => _handler);
        return services.BuildServiceProvider();
    }

    private static IAsaasAppService Asaas(ServiceProvider provider) =>
        provider.CreateScope().ServiceProvider.GetRequiredService<IAsaasAppService>();

    [Fact]
    public async Task FindCustomersByCpfCnpj_ShouldNotLeaveTheDocumentInAnyLog()
    {
        _handler.Respond(HttpStatusCode.OK, """{ "data": [ { "id": "cus_1", "name": "Ana" } ] }""");
        using var provider = BuildWithStartup();

        var customers = await Asaas(provider).FindCustomersByCpfCnpjAsync(FORMATTED_CPF);

        customers.Should().ContainSingle(c => c.Id == "cus_1");
        _handler.Requests.Single().Uri.Query.Should().Contain(CPF, "o documento vai na query para o Asaas, só não pode ir ao log");

        var all = _logs.All;
        all.Should().NotContain(CPF).And.NotContain(FORMATTED_CPF).And.NotContain("cpfCnpj")
            .And.NotContain(SANDBOX_KEY).And.NotContain("SECRET");
        _logs.Categories.Should().NotContain(c => c.StartsWith("System.Net.Http.HttpClient.Asaas"),
            "os loggers padrão do IHttpClientFactory gravam a URL completa e devem ter sido removidos");
        all.Should().Contain("GET /v3/customers respondeu 200", "fica o log próprio com método, caminho sem query e status");
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task FindCustomersByCpfCnpj_OnHttpError_ShouldKeepTheDocumentOutOfLogsAndException(HttpStatusCode status)
    {
        _handler.Respond(status, """{ "errors": [ { "code": "some_error", "description": "Falhou." } ] }""");
        using var provider = BuildWithStartup();

        var act = () => Asaas(provider).FindCustomersByCpfCnpjAsync(CPF);

        var ex = (await act.Should().ThrowAsync<AsaasException>()).Which;
        Messages(ex).Should().NotContain(CPF).And.NotContain("cpfCnpj").And.NotContain("customers?");
        _logs.All.Should().NotContain(CPF).And.NotContain("cpfCnpj").And.NotContain(SANDBOX_KEY);
    }

    [Fact]
    public async Task FindCustomersByCpfCnpj_OnNetworkFailure_ShouldKeepTheDocumentOutOfLogsAndException()
    {
        _handler.Throw(new HttpRequestException("Connection refused (api-sandbox.asaas.com:443)"));
        using var provider = BuildWithStartup();

        var act = () => Asaas(provider).FindCustomersByCpfCnpjAsync(CPF);

        var ex = (await act.Should().ThrowAsync<AsaasException>()).Which;
        Messages(ex).Should().NotContain(CPF).And.NotContain("cpfCnpj").And.NotContain("customers?");
        _logs.All.Should().NotContain(CPF).And.NotContain("cpfCnpj");
    }

    [Fact]
    public async Task CapturingProvider_ShouldSeeTheLeak_WhenTheDefaultLoggersAreKept()
    {
        // Controle: prova que o provider de teste enxergaria o vazamento dos loggers padrão.
        var services = new ServiceCollection();
        services.AddLogging(b => b.ClearProviders().SetMinimumLevel(LogLevel.Trace).AddProvider(_logs));
        services.AddHttpClient("Plain", c => c.BaseAddress = new Uri("https://api-sandbox.asaas.com/v3/"))
            .ConfigurePrimaryHttpMessageHandler(() => _handler);
        using var provider = services.BuildServiceProvider();

        await provider.GetRequiredService<IHttpClientFactory>().CreateClient("Plain").GetAsync($"customers?cpfCnpj={CPF}");

        _logs.All.Should().Contain(CPF);
    }

    /// <summary>Mensagens da exceção e das internas (o stack trace traz o nome do parâmetro <c>cpfCnpj</c>, não o valor).</summary>
    private static string Messages(Exception ex)
    {
        var messages = new List<string>();
        for (Exception? e = ex; e != null; e = e.InnerException)
            messages.Add(e.Message);
        return string.Join("\n", messages);
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<string> _entries = new();
        private readonly ConcurrentDictionary<string, byte> _categories = new();

        public string All => string.Join("\n", _entries);

        public IReadOnlyCollection<string> Categories => _categories.Keys.ToList();

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, this);

        public void Dispose() { }

        private sealed class CapturingLogger : ILogger
        {
            private readonly string _category;
            private readonly CapturingLoggerProvider _owner;

            public CapturingLogger(string category, CapturingLoggerProvider owner)
            {
                _category = category;
                _owner = owner;
            }

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull
            {
                _owner._entries.Enqueue($"[scope] {_category}: {state}");
                return null;
            }

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                _owner._categories.TryAdd(_category, 0);
                var structured = state is IEnumerable<KeyValuePair<string, object?>> pairs
                    ? string.Join(";", pairs.Select(p => $"{p.Key}={p.Value}"))
                    : string.Empty;
                _owner._entries.Enqueue($"[{logLevel}] {_category}: {formatter(state, exception)} {{{structured}}} {exception}");
            }
        }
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
