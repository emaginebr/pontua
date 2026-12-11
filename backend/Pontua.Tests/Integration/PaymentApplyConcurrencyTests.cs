using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pontua.Domain.Enums;
using Pontua.Domain.Interfaces;
using Pontua.Infra.Context;
using Pontua.Infra.Workers;

namespace Pontua.Tests.Integration;

/// <summary>
/// Ponto único e trava da conciliação contra PostgreSQL real (008, T036; <c>PONTUA_TEST_DB</c>, senão ignorados):
/// aplicações simultâneas da mesma cobrança (cartão aprovado, polling e conciliação) marcam <c>applied_at</c> uma vez e
/// produzem um único efeito; <c>pg_try_advisory_lock</c> deixa uma instância rodar por vez.
/// </summary>
[Trait("Category", "Integration")]
public sealed class PaymentApplyConcurrencyTests : IAsyncLifetime
{
    private ServiceProvider? _provider;

    public async Task InitializeAsync()
    {
        var connectionString = IntegrationFactAttribute.ConnectionString;
        if (string.IsNullOrWhiteSpace(connectionString))
            return;
        _provider = await PaymentWebhookConcurrencyTests.BuildProviderAsync(connectionString);
    }

    public async Task DisposeAsync()
    {
        if (_provider != null)
            await _provider.DisposeAsync();
    }

    [IntegrationFact]
    public async Task ThreeSimultaneousApplies_ShouldProduceASingleEffect()
    {
        var (companyId, paymentId, providerPaymentId) = await PaymentWebhookConcurrencyTests.CreatePendingContractAsync(_provider!);

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(async () =>
        {
            using var scope = _provider!.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<IPaymentEventService>().ApplyAsync(providerPaymentId);
        })));

        outcomes.Count(o => o == PaymentEventOutcome.Applied).Should().Be(1);
        outcomes.Where(o => o != PaymentEventOutcome.Applied).Should().OnlyContain(o => o == PaymentEventOutcome.NoEffect);
        await PaymentWebhookConcurrencyTests.AssertActivatedOnceAsync(_provider!, companyId, paymentId);

        using var check = _provider!.CreateScope();
        var payment = await check.ServiceProvider.GetRequiredService<PontuaContext>().Payments.AsNoTracking()
            .SingleAsync(p => p.PaymentId == paymentId);
        payment.AppliedAt.Should().NotBeNull();
    }

    [IntegrationFact]
    public async Task AdvisoryLock_ShouldLetOnlyOneInstanceRun()
    {
        using var first = _provider!.CreateScope();
        using var second = _provider!.CreateScope();
        var key = Random.Shared.NextInt64(1, long.MaxValue);

        await using var acquired = await AdvisoryLock.TryAcquireAsync(first.ServiceProvider.GetRequiredService<PontuaContext>(), key);
        var concurrent = await AdvisoryLock.TryAcquireAsync(second.ServiceProvider.GetRequiredService<PontuaContext>(), key);

        acquired.Should().NotBeNull();
        concurrent.Should().BeNull();

        await acquired!.DisposeAsync();
        await using var afterRelease = await AdvisoryLock.TryAcquireAsync(second.ServiceProvider.GetRequiredService<PontuaContext>(), key);
        afterRelease.Should().NotBeNull("a trava é liberada no descarte");
    }
}
