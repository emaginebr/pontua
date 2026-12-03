using System.Text;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Pontua.Application.Json;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.DTO.Settings;
using Pontua.Infra.AppServices;
using Pontua.Infra.Context;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Infra.Interfaces.Repository;
using Pontua.Infra.Repository;

namespace Pontua.Application;

/// <summary>Composição centralizada da aplicação (skill dotnet-architecture, Princípio VI).</summary>
public static class Startup
{
    public const int MIN_JWT_SECRET_BYTES = 32;
    public const string CORS_POLICY = "PontuaCors";
    public const string CONNECTION_STRING_NAME = "PontuaContext";
    public const string DATABASE_SECTION = "Database";

    public static IServiceCollection ConfigurePontua(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        // Settings (IOptions)
        services.Configure<JwtSettings>(configuration.GetSection("Jwt"));
        services.Configure<GoogleSettings>(configuration.GetSection("Google"));
        services.Configure<AppSettings>(configuration.GetSection("App"));
        services.Configure<CorsSettings>(configuration.GetSection("Cors"));
        services.Configure<DatabaseSettings>(configuration.GetSection(DATABASE_SECTION));
        services.Configure<PaymentSettings>(configuration.GetSection(PaymentSettings.SECTION));
        services.Configure<AsaasSettings>(configuration.GetSection(AsaasSettings.SECTION_NAME));

        // DbContext e transação
        var connectionString = configuration.GetConnectionString(CONNECTION_STRING_NAME) ?? string.Empty;
        services.AddDbContext<PontuaContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<INsrAllocator, NsrAllocator>();

        // Repositories
        services.AddScoped<IUserRepository<User>, UserRepository>();
        services.AddScoped<ICompanyRepository<Company>, CompanyRepository>();
        services.AddScoped<IPositionRepository<Position>, PositionRepository>();
        services.AddScoped<IMemberRepository<Member, MemberPosition>, MemberRepository>();
        services.AddScoped<ITeamRepository<Team, TeamMember, TeamManager>, TeamRepository>();
        services.AddScoped<IScheduleRepository<Schedule>, ScheduleRepository>();
        services.AddScoped<IInvitationRepository<Invitation>, InvitationRepository>();
        services.AddScoped<IPunchRepository<Punch, PunchStatusChange>, PunchRepository>();
        services.AddScoped<ISubscriptionRepository<CompanySubscription, PlanChange>, SubscriptionRepository>();
        services.AddScoped<IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent>, BillingRepository>(); // 005

        // AppServices
        services.AddScoped<IGoogleTokenAppService, GoogleTokenAppService>();
        // 005 (R-09): Payment:Provider escolhe a porta de pagamento (Asaas ou simulado), validado na subida.
        services.AddPontuaPayment(configuration, environment);

        // Validators (FluentValidation) do Domain
        services.AddValidatorsFromAssembly(typeof(DateRangeResolver).Assembly, ServiceLifetime.Scoped);

        // Domain Services transversais
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<ICompanyClock, CompanyClock>();
        services.AddSingleton<IScheduleResolver, ScheduleResolver>();
        services.AddScoped<ICompanyAccessPolicy, CompanyAccessPolicy>();
        services.AddScoped<ITokenService, TokenService>();
        services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();

        // Domain Services das histórias (Auth, Company, Position, Member, Invitation, Punch, Approval, Summary)
        // são registrados aqui conforme forem implementados.
        services.AddScoped<IAuthService, AuthService>();            // US1
        services.AddScoped<ICompanyService, CompanyService>();      // US1
        services.AddScoped<IPositionService, PositionService>();    // US2
        services.AddScoped<IInvitationService, InvitationService>(); // US3
        services.AddScoped<IMemberService, MemberService>();        // US3 (consultas) e US7 (administração)
        services.AddScoped<IPunchService, PunchService>();          // US4 e US5 (manual, cancelamento)
        services.AddScoped<ISummaryService, SummaryService>();      // US4
        services.AddScoped<IApprovalService, ApprovalService>();    // US6
        services.AddScoped<ITeamService, TeamService>();            // 003: US2 e US3 (equipes, colaboradores, gerentes)
        services.AddScoped<ITeamOverviewService, TeamOverviewService>(); // 003: US4 (visão de equipes)
        services.AddScoped<ISubscriptionService, SubscriptionService>(); // 004: planos de assinatura
        services.AddScoped<IPlanLimitGuard, PlanLimitGuard>();          // 004: limites do plano
        services.AddScoped<IPaymentEventService, PaymentEventService>(); // 005: webhook e reconciliação
        services.AddScoped<IBillingService, BillingService>();          // 005: dados de cobrança e cobranças

        // JSON da API: camelCase, enums como string camelCase, horários HH:mm.
        services.Configure<JsonOptions>(options => options.JsonSerializerOptions.ConfigurePontuaJson());

        services.AddPontuaAuthentication(configuration);
        services.AddPontuaCors(configuration, environment);

        // GET /health inclui a conexão com o PostgreSQL.
        services.AddHealthChecks().AddNpgSql(_ => connectionString, name: "postgresql", tags: new[] { "db" });

        return services;
    }

    /// <summary>
    /// Provedor de pagamento (005, R-09, FR-020/FR-022): <c>Payment:Provider</c> = <c>asaas</c> registra o
    /// <see cref="AsaasAppService"/> (HttpClient nomeado com URL do ambiente, timeout, User-Agent e, no lugar dos loggers
    /// padrão, o <see cref="AsaasHttpClientLogger"/> — sem query string, headers ou corpo) e o gateway Asaas;
    /// <c>simulated</c> (padrão fora de Production) registra o simulado. A subida falha — com mensagens que nomeiam o
    /// item, nunca o valor — quando: provedor desconhecido; Production sem provedor ou com <c>simulated</c>; Asaas sem
    /// chave/token ou com chave de outro ambiente.
    /// </summary>
    public static void AddPontuaPayment(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var payment = configuration.GetSection(PaymentSettings.SECTION).Get<PaymentSettings>() ?? new PaymentSettings();
        var asaas = configuration.GetSection(AsaasSettings.SECTION_NAME).Get<AsaasSettings>() ?? new AsaasSettings();
        EnsurePaymentConfiguration(payment, asaas, environment.IsProduction());

        if (!payment.UsesAsaas)
        {
            services.AddScoped<IPaymentGatewayAppService, SimulatedPaymentGatewayAppService>();
            return;
        }

        services.AddHttpClient(AsaasAppService.HTTP_CLIENT_NAME, (sp, client) =>
        {
            var settings = sp.GetRequiredService<IOptions<AsaasSettings>>().Value;
            client.BaseAddress = new Uri(settings.ResolveApiUrl());
            client.Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds);
            client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            client.DefaultRequestHeaders.UserAgent.ParseAdd(settings.UserAgent.Trim());
        })
            // SC-005: os loggers padrão (System.Net.Http.HttpClient.Asaas.*) gravam a URL completa — a busca de clientes
            // leva o CPF/CNPJ na query. Saem todos; fica só o log próprio, com método, caminho sem query e status.
            .RemoveAllLoggers()
            .AddLogger(sp => new AsaasHttpClientLogger(sp.GetRequiredService<ILogger<AsaasHttpClientLogger>>()));
        services.AddScoped<IAsaasAppService, AsaasAppService>();
        services.AddScoped<IPaymentGatewayAppService, AsaasPaymentGatewayAppService>();
    }

    /// <summary>Recusa a configuração de pagamento perigosa (FR-020); a mensagem lista os itens, nunca os valores.</summary>
    public static void EnsurePaymentConfiguration(PaymentSettings payment, AsaasSettings asaas, bool isProduction)
    {
        var errors = payment.Validate(isProduction).ToList();
        if (errors.Count == 0 && payment.UsesAsaas)
            errors.AddRange(asaas.Validate());
        if (errors.Count > 0)
            throw new InvalidOperationException("Configuração de pagamento inválida: " + string.Join(" ", errors));
    }

    /// <summary>Registra na subida o provedor e o ambiente de pagamento — nunca a chave nem o token.</summary>
    public static void LogPaymentProvider(this IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(Startup).FullName!);
        var gateway = scope.ServiceProvider.GetRequiredService<IPaymentGatewayAppService>();
        if (gateway.Mode == Pontua.DTO.Payments.GatewayCodes.MODE_SIMULATED)
        {
            logger.LogWarning("Pagamento SIMULADO: nenhuma cobrança real é feita (só para desenvolvimento e testes).");
            return;
        }

        var asaas = scope.ServiceProvider.GetRequiredService<IOptions<AsaasSettings>>().Value;
        logger.LogInformation("Pagamento pelo Asaas em {Environment} ({ApiUrl}).", asaas.Environment, asaas.ResolveApiUrl());
    }

    /// <summary>
    /// Aplica as migrações pendentes do <see cref="PontuaContext"/> somente quando <c>Database:MigrateOnStartup</c>
    /// é <c>true</c> (homologação/Docker). Nos demais ambientes não faz nada.
    /// </summary>
    public static async Task MigratePontuaDatabaseIfEnabledAsync(
        this IServiceProvider serviceProvider,
        IConfiguration configuration,
        CancellationToken cancellationToken = default)
    {
        var settings = configuration.GetSection(DATABASE_SECTION).Get<DatabaseSettings>() ?? new DatabaseSettings();
        if (!settings.MigrateOnStartup)
            return;

        using var scope = serviceProvider.CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(Startup).FullName!);
        var context = scope.ServiceProvider.GetRequiredService<PontuaContext>();

        var pending = (await context.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        if (pending.Count == 0)
        {
            logger.LogInformation("Database:MigrateOnStartup ativo: nenhuma migração pendente.");
            return;
        }

        logger.LogInformation("Database:MigrateOnStartup ativo: aplicando {Count} migração(ões): {Migrations}",
            pending.Count, string.Join(", ", pending));
        await context.Database.MigrateAsync(cancellationToken);
    }

    /// <summary>JWT Bearer HMAC-SHA256; a API não inicia sem <c>Jwt:Secret</c> com pelo menos 32 bytes.</summary>
    private static void AddPontuaAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var jwt = configuration.GetSection("Jwt").Get<JwtSettings>() ?? new JwtSettings();
        EnsureJwtSecret(jwt.Secret);

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Secret)),
                    ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },
                    ClockSkew = TimeSpan.FromMinutes(1),
                    NameClaimType = "name"
                };
            });
        services.AddAuthorization();
    }

    public static void EnsureJwtSecret(string? secret)
    {
        if (string.IsNullOrEmpty(secret) || Encoding.UTF8.GetByteCount(secret) < MIN_JWT_SECRET_BYTES)
            throw new InvalidOperationException(
                $"Jwt:Secret deve ter pelo menos {MIN_JWT_SECRET_BYTES} bytes. Defina a variável de ambiente Jwt__Secret.");
    }

    /// <summary>CORS: qualquer origem só em Development; nos demais ambientes, apenas <c>Cors:AllowedOrigins</c>.</summary>
    private static void AddPontuaCors(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddCors(options =>
        {
            options.AddPolicy(CORS_POLICY, policy =>
            {
                if (environment.IsDevelopment())
                {
                    policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
                    return;
                }

                var cors = configuration.GetSection("Cors").Get<CorsSettings>() ?? new CorsSettings();
                var origins = cors.AllowedOrigins.Where(o => !string.IsNullOrWhiteSpace(o)).ToArray();
                if (origins.Length > 0)
                    policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod();
            });
        });
    }
}
