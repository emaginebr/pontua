using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Pontua.Application;
using Pontua.Domain.Enums;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.DTO.Companies;
using Pontua.DTO.Payments;
using Pontua.Infra.Context;
using Pontua.Infra.Interfaces.AppServices;

namespace Pontua.Tests.Integration;

/// <summary>
/// Webhook do Asaas contra PostgreSQL real (<c>PONTUA_TEST_DB</c>, 005 T019): o id do evento é único e a assinatura é
/// travada (<c>FOR UPDATE</c>) — entregas simultâneas do mesmo evento, ou webhook e reconciliação ao mesmo tempo,
/// produzem uma única troca de plano e uma única linha no histórico (FR-015, SC-003). O provedor é um falso que
/// confirma a cobrança (nada sai da máquina).
/// </summary>
[Trait("Category", "Integration")]
public sealed class PaymentWebhookConcurrencyTests : IAsyncLifetime
{
    private ServiceProvider? _provider;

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
                ["Jwt:Issuer"] = "pontua",
                ["Jwt:Audience"] = "pontua",
                ["App:FrontendBaseUrl"] = "http://localhost:5173"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.ConfigurePontua(configuration, new TestHostEnvironment());
        services.AddScoped<IPaymentGatewayAppService, ConfirmingGateway>(); // substitui o simulado
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PontuaContext>().Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (_provider != null)
            await _provider.DisposeAsync();
    }

    [IntegrationFact]
    public async Task FiveSimultaneousDeliveriesOfTheSameEvent_ShouldChangeThePlanOnce()
    {
        var (companyId, paymentId, providerPaymentId) = await CreatePendingContractAsync();
        var eventId = $"evt_{Guid.NewGuid():N}";

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(async () =>
        {
            using var scope = _provider!.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<IPaymentEventService>().HandleWebhookAsync(new PaymentWebhookInfo
            {
                ProviderEventId = eventId,
                Event = "PAYMENT_RECEIVED",
                ProviderPaymentId = providerPaymentId,
                Status = GatewayCodes.STATUS_CONFIRMED,
                ReleasesAccess = true
            });
        })));

        outcomes.Count(o => o == PaymentEventOutcome.Applied).Should().Be(1);
        outcomes.Count(o => o == PaymentEventOutcome.Duplicate).Should().Be(4);
        await AssertActivatedOnceAsync(companyId, paymentId);

        using var check = _provider!.CreateScope();
        var context = check.ServiceProvider.GetRequiredService<PontuaContext>();
        (await context.PaymentWebhookEvents.CountAsync(e => e.ProviderEventId == eventId)).Should().Be(1);
    }

    [IntegrationFact]
    public async Task WebhookAndReconciliationAtTheSameTime_ShouldChangeThePlanOnce()
    {
        var (companyId, paymentId, providerPaymentId) = await CreatePendingContractAsync();

        var tasks = Enumerable.Range(0, 6).Select(i => Task.Run(async () =>
        {
            using var scope = _provider!.CreateScope();
            var events = scope.ServiceProvider.GetRequiredService<IPaymentEventService>();
            if (i % 2 == 0)
                return await events.HandleWebhookAsync(new PaymentWebhookInfo
                {
                    ProviderEventId = $"evt_{Guid.NewGuid():N}",
                    Event = "PAYMENT_CONFIRMED",
                    ProviderPaymentId = providerPaymentId,
                    Status = GatewayCodes.STATUS_CONFIRMED,
                    ReleasesAccess = true
                });
            return await events.ApplyAsync(providerPaymentId, GatewayCodes.STATUS_CONFIRMED, synced: true);
        }));
        var outcomes = await Task.WhenAll(tasks);

        outcomes.Count(o => o == PaymentEventOutcome.Applied).Should().Be(1);
        await AssertActivatedOnceAsync(companyId, paymentId);
    }

    [IntegrationFact]
    public async Task SecondPendingChangeAttempt_ShouldBeRefusedByTheUniqueIndex()
    {
        var (companyId, _, _) = await CreatePendingContractAsync();

        using var scope = _provider!.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PontuaContext>();
        context.Payments.Add(NewPayment(companyId, $"pay_{Guid.NewGuid():N}"));
        var act = () => context.SaveChangesAsync();

        (await act.Should().ThrowAsync<DbUpdateException>()).Which.InnerException!.Message
            .Should().Contain(PontuaContext.PAYMENTS_COMPANY_PENDING_CHANGE_INDEX);
    }

    private async Task AssertActivatedOnceAsync(long companyId, long paymentId)
    {
        using var scope = _provider!.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PontuaContext>();
        var subscription = await context.CompanySubscriptions.AsNoTracking().SingleAsync(s => s.CompanyId == companyId);
        subscription.Plan.Should().Be(PlanCode.Team);
        subscription.ProviderSubscriptionId.Should().NotBeNull();
        (await context.PlanChanges.CountAsync(c => c.CompanyId == companyId && c.Kind == PlanChangeKind.Upgrade)).Should().Be(1);
        (await context.PlanChanges.SingleAsync(c => c.CompanyId == companyId && c.Kind == PlanChangeKind.Upgrade)).PaymentId
            .Should().Be(paymentId);
        (await context.Payments.AsNoTracking().SingleAsync(p => p.PaymentId == paymentId)).Status.Should().Be(PaymentStatus.Confirmed);
    }

    private async Task<(long CompanyId, long PaymentId, string ProviderPaymentId)> CreatePendingContractAsync()
    {
        using var scope = _provider!.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PontuaContext>();
        var now = DateTime.UtcNow;
        var owner = new User
        {
            Name = "Responsável", Email = $"teste-{Guid.NewGuid():N}@pontua.test", PasswordHash = "x", CreatedAt = now, UpdatedAt = now
        };
        context.Users.Add(owner);
        await context.SaveChangesAsync();

        var company = await scope.ServiceProvider.GetRequiredService<ICompanyService>()
            .CreateAsync(owner.UserId, new CompanyInsertInfo { Name = $"Empresa de teste {Guid.NewGuid():N}" });

        var providerPaymentId = $"pay_{Guid.NewGuid():N}";
        var payment = NewPayment(company.CompanyId, providerPaymentId);
        payment.CreatedByUserId = owner.UserId;
        context.Payments.Add(payment);
        await context.SaveChangesAsync();
        return (company.CompanyId, payment.PaymentId, providerPaymentId);
    }

    private static Payment NewPayment(long companyId, string providerPaymentId)
    {
        var now = DateTime.UtcNow;
        return new Payment
        {
            CompanyId = companyId,
            Kind = PaymentKind.Contract,
            Plan = PlanCode.Team,
            BillingPeriod = BillingPeriod.Monthly,
            AmountCents = 3990,
            Method = PaymentMethod.Pix,
            Status = PaymentStatus.Pending,
            DueDate = DateOnly.FromDateTime(now),
            ProviderPaymentId = providerPaymentId,
            ProviderSubscriptionId = $"sub_{Guid.NewGuid():N}",
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    /// <summary>Provedor falso que confirma toda cobrança consultada (modo sandbox, sem rede).</summary>
    private sealed class ConfirmingGateway : IPaymentGatewayAppService
    {
        public string Mode => GatewayCodes.MODE_SANDBOX;
        public Task<string> EnsureCustomerAsync(GatewayCustomerRequest request) => Task.FromResult("cus_test");
        public Task<GatewaySubscriptionResult> CreateSubscriptionAsync(GatewaySubscriptionRequest request) => throw new NotSupportedException();
        public Task UpdateSubscriptionAsync(string providerSubscriptionId, GatewaySubscriptionUpdate update) => Task.CompletedTask;
        public Task CancelSubscriptionAsync(string providerSubscriptionId) => Task.CompletedTask;
        public Task<List<GatewayPaymentInfo>> ListSubscriptionPaymentsAsync(string providerSubscriptionId) =>
            Task.FromResult(new List<GatewayPaymentInfo>());
        public Task<GatewayPaymentInfo?> GetPaymentAsync(string providerPaymentId) =>
            Task.FromResult<GatewayPaymentInfo?>(new GatewayPaymentInfo { ProviderPaymentId = providerPaymentId, Status = GatewayCodes.STATUS_CONFIRMED });
        public Task CancelPaymentAsync(string providerPaymentId) => Task.CompletedTask;
        public Task RefundPaymentAsync(string providerPaymentId) => Task.CompletedTask;
        public Task<GatewayPaymentInstructions> GetPaymentInstructionsAsync(string providerPaymentId, string method) =>
            Task.FromResult(new GatewayPaymentInstructions());
        public Task<GatewayPaymentInfo?> ChargeRenewalAsync(GatewaySubscriptionRequest request) => Task.FromResult<GatewayPaymentInfo?>(null);
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "Pontua.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
