using Microsoft.AspNetCore.Http;
using System.Security.Claims;
using System.Text;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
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
using Pontua.Application.RateLimiting;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.DTO.Settings;
using Pontua.Infra.AppServices;
using Pontua.Infra.Context;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Infra.Interfaces.Repository;
using Pontua.Infra.Repository;
using Pontua.Infra.Workers;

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
        services.Configure<PaymentsSettings>(configuration.GetSection(PaymentsSettings.SECTION_NAME));   // 008
        services.Configure<SecuritySettings>(configuration.GetSection(SecuritySettings.SECTION_NAME));   // 008
        services.Configure<EmailSettings>(configuration.GetSection(EmailSettings.SECTION_NAME));             // 007
        services.Configure<MailerSendSettings>(configuration.GetSection(MailerSendSettings.SECTION_NAME));   // 007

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
        services.AddScoped<IDayJustificationRepository<DayJustification>, DayJustificationRepository>();
        services.AddScoped<IRegionRepository<Region>, RegionRepository>();     // 014
        services.AddScoped<IHolidayRepository<Holiday>, HolidayRepository>();  // 014
        services.AddScoped<ISubscriptionRepository<CompanySubscription, PlanChange>, SubscriptionRepository>();
        services.AddScoped<IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent, CompanySavedCard, PaymentReconciliationRun>, BillingRepository>(); // 005
        services.AddScoped<IEmailVerificationRepository<EmailVerification>, EmailVerificationRepository>(); // 007
        services.AddScoped<IPasswordResetRepository<PasswordReset>, PasswordResetRepository>();             // 007
        services.AddScoped<IEmailMessageRepository<EmailMessage>, EmailMessageRepository>();                // 007

        // AppServices
        services.AddScoped<IGoogleTokenAppService, GoogleTokenAppService>();
        // 005 (R-09): Payment:Provider escolhe a porta de pagamento (Asaas ou simulado), validado na subida.
        services.AddPontuaPayment(configuration, environment);
        // 007 (R-01/R-02/R-03): Email:Provider escolhe a porta de envio (MailerSend ou log), validado na subida; outbox
        // e dispatcher em segundo plano.
        services.AddPontuaEmail(configuration, environment);
        // 007 (R-06): versão de sessão com cache em memória de 60 s (validação do JWT sem ir ao banco a cada requisição).
        services.AddMemoryCache();
        services.AddScoped<ISessionVersionStore, SessionVersionStore>();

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
        services.AddScoped<IDayJustificationService, DayJustificationService>(); // 012
        services.AddScoped<ITeamService, TeamService>();            // 003: US2 e US3 (equipes, colaboradores, gerentes)
        services.AddScoped<ITeamOverviewService, TeamOverviewService>(); // 003: US4 (visão de equipes)
        services.AddScoped<IHolidayCalendarLoader, HolidayCalendarLoader>(); // 014: feriados na resolução da jornada
        services.AddScoped<IHolidayService, HolidayService>();       // 014: US1/US2
        services.AddScoped<IRegionService, RegionService>();         // 014: US3
        services.AddScoped<ISubscriptionService, SubscriptionService>(); // 004: planos de assinatura
        // 008: o SubscriptionService aplica o cartão aprovado pelo ponto único, que depende dele (ciclo) → fábrica.
        services.AddScoped<Func<IPaymentEventService>>(sp => () => sp.GetRequiredService<IPaymentEventService>());
        services.AddScoped<IPlanLimitGuard, PlanLimitGuard>();          // 004: limites do plano
        services.AddScoped<IPaymentEventService, PaymentEventService>(); // 005: webhook e reconciliação
        services.AddScoped<IBillingService, BillingService>();          // 005: dados de cobrança e cobranças
        services.AddScoped<ISavedCardService, SavedCardService>();      // 008 (R-10): cartão salvo da empresa
        services.AddScoped<IPaymentEmails, PaymentEmails>();            // 008 (R-06): avisos de cobrança pelo Pontua
        services.AddScoped<IEmailVerificationService, EmailVerificationService>(); // 007: código de validação do email
        services.AddScoped<IOnboardingService, OnboardingService>();               // 007: assistente de cadastro
        services.AddScoped<IPasswordResetService, PasswordResetService>();         // 007: recuperação de senha

        // JSON da API: camelCase, enums como string camelCase, horários HH:mm.
        services.Configure<JsonOptions>(options => options.JsonSerializerOptions.ConfigurePontuaJson());

        services.AddPontuaAuthentication(configuration);
        services.AddPontuaCors(configuration, environment);
        services.AddPontuaRateLimiting();
        services.AddPontuaForwardedHeaders();

        // GET /health inclui a conexão com o PostgreSQL.
        services.AddHealthChecks().AddNpgSql(_ => connectionString, name: "postgresql", tags: new[] { "db" });

        return services;
    }

    /// <summary>
    /// Provedor de pagamento (005, R-09, FR-020/FR-022; 008, R-07): <c>Payment:Provider</c> = <c>asaas</c> com
    /// <c>Asaas:ApiKey</c> registra o <see cref="AsaasAppService"/> (HttpClient nomeado com URL do ambiente, timeout,
    /// User-Agent e, no lugar dos loggers padrão, o <see cref="AsaasHttpClientLogger"/> — sem query string, headers ou
    /// corpo; mais o cliente de download do PDF do boleto, sem a chave) e o gateway real; <c>asaas</c> <b>sem</b> chave
    /// registra o <see cref="DisabledPaymentGatewayAppService"/> (a API sobe, inclusive em Production, com o pagamento
    /// desligado); <c>simulated</c> (padrão fora de Production) registra o simulado. A subida falha — com mensagens que
    /// nomeiam o item, nunca o valor — quando: provedor desconhecido; Production sem provedor ou com <c>simulated</c>;
    /// chave de outro ambiente ou chave sem token do webhook; <c>Payments:*</c> inválido; <c>Security:SecretEncryptionKey</c>
    /// presente e inválida. Registra também o <see cref="IClientIpAccessor"/> (<c>remoteIp</c> do cartão), a porta dos
    /// avisos (<see cref="IPaymentWebhookAppService"/>) e, com <c>asaas</c>, a conciliação em segundo plano
    /// (<see cref="PaymentReconciliationService"/>).
    /// </summary>
    public static void AddPontuaPayment(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var payment = configuration.GetSection(PaymentSettings.SECTION).Get<PaymentSettings>() ?? new PaymentSettings();
        var asaas = configuration.GetSection(AsaasSettings.SECTION_NAME).Get<AsaasSettings>() ?? new AsaasSettings();
        var payments = configuration.GetSection(PaymentsSettings.SECTION_NAME).Get<PaymentsSettings>() ?? new PaymentsSettings();
        var security = configuration.GetSection(SecuritySettings.SECTION_NAME).Get<SecuritySettings>() ?? new SecuritySettings();
        EnsurePaymentConfiguration(payment, asaas, environment.IsProduction());
        EnsurePaymentRulesConfiguration(payments, security);

        services.AddHttpContextAccessor();
        services.AddScoped<IClientIpAccessor, HttpContextClientIpAccessor>();
        // 008 (R-05): avisos em /api/webhooks/payments; sem token configurado todo aviso recebe 401.
        services.AddScoped<IPaymentWebhookAppService, AsaasWebhookAppService>();
        // 008 (R-10): cifra do token do cartão salvo só com a chave; sem ela o SavedCardService fica desligado.
        if (security.IsSavedCardEnabled)
            services.AddSingleton<ISecretProtector, AesGcmSecretProtector>();

        if (!payment.UsesAsaas)
        {
            services.AddScoped<IPaymentGatewayAppService, SimulatedPaymentGatewayAppService>();
            return;
        }

        // 008 (R-05): conciliação em segundo plano só com o provedor real (desligado → só as partes locais).
        services.AddSingleton<IPaymentReconciliationRunner, PaymentReconciliationRunner>();
        services.AddHostedService<PaymentReconciliationService>();

        if (!asaas.IsEnabled)
        {
            // 008 (R-07): sem chave = pagamento desligado; ações que cobram respondem 503 payment_unavailable.
            services.AddScoped<IPaymentGatewayAppService, DisabledPaymentGatewayAppService>();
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
        // 008 (R-02): PDF do boleto (outro host, sem a chave de API); mesmos cuidados de log.
        services.AddHttpClient(AsaasAppService.DOWNLOAD_HTTP_CLIENT_NAME, (sp, client) =>
        {
            var settings = sp.GetRequiredService<IOptions<AsaasSettings>>().Value;
            client.Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds);
            client.DefaultRequestHeaders.Accept.ParseAdd("application/pdf");
            client.DefaultRequestHeaders.UserAgent.ParseAdd(settings.UserAgent.Trim());
        })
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

    /// <summary>
    /// 008: regras de pagamento (<c>Payments:*</c>) e chave de cifragem do cartão salvo
    /// (<c>Security:SecretEncryptionKey</c>, opcional; presente e inválida derruba a subida). Nunca mostra valores.
    /// </summary>
    public static void EnsurePaymentRulesConfiguration(PaymentsSettings payments, SecuritySettings security)
    {
        var errors = payments.Validate().Concat(security.Validate()).ToList();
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

        if (gateway.Mode == Pontua.DTO.Payments.GatewayCodes.MODE_DISABLED)
        {
            logger.LogWarning("Pagamento DESLIGADO: Payment:Provider = asaas sem Asaas:ApiKey. Ações que cobram respondem 503 " +
                              "(payment_unavailable); o ponto e as leituras seguem funcionando.");
            return;
        }

        var asaas = scope.ServiceProvider.GetRequiredService<IOptions<AsaasSettings>>().Value;
        logger.LogInformation("Pagamento pelo Asaas em {Environment} ({ApiUrl}).", asaas.Environment, asaas.ResolveApiUrl());
        var security = scope.ServiceProvider.GetRequiredService<IOptions<SecuritySettings>>().Value;
        if (!security.IsSavedCardEnabled)
            logger.LogInformation("Cartão salvo desligado (Security:SecretEncryptionKey ausente).");
    }

    /// <summary>
    /// Envio de email (007, R-01/R-02/R-03): <c>Email:Provider</c> = <c>mailersend</c> registra o
    /// <see cref="MailerSendAppService"/> (HttpClient nomeado com URL e timeout e, no lugar dos loggers padrão, o
    /// <see cref="MailerSendHttpClientLogger"/> — sem headers nem corpo) atrás do <see cref="MailerSendEmailAppService"/>;
    /// <c>log</c> (padrão fora de Production) registra o <see cref="LogEmailAppService"/>. A subida falha — com mensagens
    /// que nomeiam o item, nunca o valor — com provedor desconhecido, Production sem <c>mailersend</c> ou MailerSend sem
    /// token/remetente. Registra também o outbox e, se <c>Email:DispatcherEnabled</c>, o <see cref="EmailDispatcherService"/>.
    /// Registra também o <see cref="EmailTemplateRenderer"/> (templates embutidos, R-04).
    /// </summary>
    public static void AddPontuaEmail(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var email = configuration.GetSection(EmailSettings.SECTION_NAME).Get<EmailSettings>() ?? new EmailSettings();
        var mailerSend = configuration.GetSection(MailerSendSettings.SECTION_NAME).Get<MailerSendSettings>() ?? new MailerSendSettings();
        EnsureEmailConfiguration(email, mailerSend, environment.IsProduction());

        services.AddSingleton<IEmailDispatchSignal, EmailDispatchSignal>();
        // R-04: templates embutidos em Pontua.Infra/EmailTemplates/ (lidos uma vez; appUrl = App:FrontendBaseUrl).
        services.AddSingleton<IEmailTemplateRenderer, EmailTemplateRenderer>();
        services.AddScoped<IEmailOutbox, EmailOutbox>();

        if (email.UsesMailerSend)
        {
            services.AddHttpClient(MailerSendAppService.HTTP_CLIENT_NAME, (sp, client) =>
            {
                var settings = sp.GetRequiredService<IOptions<MailerSendSettings>>().Value;
                client.BaseAddress = new Uri(settings.ResolveApiUrl());
                client.Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds);
            })
                // Os loggers padrão gravariam a URL e, em Trace, headers: saem todos; fica o log próprio, sem token nem corpo.
                .RemoveAllLoggers()
                .AddLogger(sp => new MailerSendHttpClientLogger(sp.GetRequiredService<ILogger<MailerSendHttpClientLogger>>()));
            services.AddScoped<IMailerSendAppService, MailerSendAppService>();
            services.AddScoped<IEmailAppService, MailerSendEmailAppService>();
        }
        else
        {
            var showContent = environment.IsDevelopment(); // R-02: código/link visíveis no log só em Development
            services.AddSingleton(sp => new LogEmailAppService(sp.GetRequiredService<ILogger<LogEmailAppService>>(), showContent));
            services.AddSingleton<IEmailAppService>(sp => sp.GetRequiredService<LogEmailAppService>());
        }

        if (email.DispatcherEnabled)
            services.AddHostedService<EmailDispatcherService>();
    }

    /// <summary>Recusa a configuração de email inválida; a mensagem lista os itens, nunca os valores.</summary>
    public static void EnsureEmailConfiguration(EmailSettings email, MailerSendSettings mailerSend, bool isProduction)
    {
        var errors = email.Validate(isProduction).ToList();
        if (errors.Count == 0 && email.UsesMailerSend)
            errors.AddRange(mailerSend.Validate());
        if (errors.Count > 0)
            throw new InvalidOperationException("Configuração de email inválida: " + string.Join(" ", errors));
    }

    /// <summary>Registra na subida o provedor de email — nunca o token.</summary>
    public static void LogEmailProvider(this IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(Startup).FullName!);
        var emailAppService = scope.ServiceProvider.GetRequiredService<IEmailAppService>();
        if (emailAppService.Provider == EmailSettings.PROVIDER_LOG)
        {
            logger.LogWarning("Email em modo LOG: nenhum email é enviado (só para desenvolvimento e testes).");
            return;
        }

        var mailerSend = scope.ServiceProvider.GetRequiredService<IOptions<MailerSendSettings>>().Value;
        var from = mailerSend.FromEmail.Trim();
        logger.LogInformation("Email pela MailerSend ({ApiUrl}), remetente no domínio {Domain}.",
            mailerSend.ResolveApiUrl(), from[(from.LastIndexOf('@') + 1)..]);
    }

    /// <summary>
    /// Rate limiter nativo (007, R-07): políticas <see cref="RateLimitPolicies.AUTH_ANON"/> (IP, 10/min) e
    /// <see cref="RateLimitPolicies.AUTH_VERIFY"/> (usuário, 20/10 min), aplicadas por atributo nos endpoints.
    /// </summary>
    public static void AddPontuaRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = RateLimitPolicies.OnRejectedAsync;
            options.AddPolicy(RateLimitPolicies.AUTH_ANON, new AuthAnonRateLimitPolicy());
            options.AddPolicy(RateLimitPolicies.AUTH_VERIFY, new AuthVerifyRateLimitPolicy());
        });
    }

    /// <summary>
    /// IP real do cliente atrás do ingress (007, R-07): aceita <c>X-Forwarded-For</c>/<c>X-Forwarded-Proto</c> do proxy
    /// imediatamente anterior (<c>ForwardLimit = 1</c> — usa só o último salto, que o cliente não controla). As redes
    /// conhecidas são limpas porque o IP do ingress no cluster não é fixo.
    /// </summary>
    public static void AddPontuaForwardedHeaders(this IServiceCollection services)
    {
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            options.KnownNetworks.Clear();
            options.KnownProxies.Clear();
        });
    }

    /// <summary>
    /// Confere a claim <c>sv</c> do token com a versão de sessão atual do usuário (007, R-06). Falso → 401: usuário
    /// inexistente, <c>sub</c>/<c>sv</c> inválidos ou sessão encerrada (redefinição/troca de senha). Token sem <c>sv</c>
    /// (emitido antes da 007) vale como a versão inicial.
    /// </summary>
    public static async Task<bool> IsSessionCurrentAsync(ClaimsPrincipal principal, ISessionVersionStore store,
        CancellationToken cancellationToken = default)
    {
        if (!long.TryParse(principal.FindFirst("sub")?.Value, out var userId))
            return false;
        var tokenVersion = TokenService.ReadSessionVersion(principal);
        if (tokenVersion == null)
            return false;
        var current = await store.GetAsync(userId, cancellationToken);
        return current != null && current.Value == tokenVersion.Value;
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
                options.Events = new JwtBearerEvents
                {
                    // 007 (R-06): sessão encerrada pela troca/redefinição de senha → 401 (cache de 60 s por usuário).
                    OnTokenValidated = async context =>
                    {
                        var store = context.HttpContext.RequestServices.GetRequiredService<ISessionVersionStore>();
                        if (context.Principal == null
                            || !await IsSessionCurrentAsync(context.Principal, store, context.HttpContext.RequestAborted))
                            context.Fail("Sessão encerrada.");
                    }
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
