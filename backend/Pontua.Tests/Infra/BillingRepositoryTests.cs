using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Pontua.Domain.Enums;
using Pontua.Domain.Models;
using Pontua.Infra.Context;
using Pontua.Infra.Repository;

namespace Pontua.Tests.Infra;

/// <summary>
/// Operações novas do repositório de cobrança (008 T008) sobre o EF InMemory: aplicação única (<c>applied_at</c>), cartão
/// salvo por empresa, fila da conciliação e rodada diária única. A concorrência real fica nos testes de integração.
/// </summary>
public class BillingRepositoryTests
{
    private const long COMPANY = 1;
    private static readonly DateTime NOW = new(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

    private readonly PontuaContext _context;
    private readonly BillingRepository _sut;

    public BillingRepositoryTests()
    {
        var options = new DbContextOptionsBuilder<PontuaContext>().UseInMemoryDatabase($"billing-{Guid.NewGuid():N}").Options;
        _context = new PontuaContext(options);
        _sut = new BillingRepository(_context);
    }

    private Payment AddPayment(PaymentStatus status = PaymentStatus.Pending, DateTime? lastSyncedAt = null, string? providerId = "pay_x",
        DateTime? appliedAt = null)
    {
        var payment = new Payment
        {
            CompanyId = COMPANY, Kind = PaymentKind.Contract, Plan = PlanCode.Team, BillingPeriod = BillingPeriod.Monthly,
            ListAmountCents = 3990, AmountCents = 3990, Method = PaymentMethod.Pix, Status = status, DueDate = new DateOnly(2026, 12, 12),
            ProviderPaymentId = providerId, LastSyncedAt = lastSyncedAt, AppliedAt = appliedAt, CreatedAt = NOW, UpdatedAt = NOW
        };
        _context.Payments.Add(payment);
        _context.SaveChanges();
        return payment;
    }

    [Fact]
    public async Task TryMarkAppliedAsync_ShouldApplyOnlyOnce()
    {
        var payment = AddPayment();

        (await _sut.TryMarkAppliedAsync(payment.PaymentId, NOW)).Should().BeTrue();
        (await _sut.TryMarkAppliedAsync(payment.PaymentId, NOW.AddMinutes(1))).Should().BeFalse("já aplicada");

        var stored = await _context.Payments.AsNoTracking().SingleAsync();
        stored.AppliedAt.Should().Be(NOW);
        stored.Status.Should().Be(PaymentStatus.Confirmed);
        stored.ConfirmedAt.Should().Be(NOW);
    }

    [Fact]
    public async Task TryMarkAppliedAsync_ShouldReturnFalse_ForUnknownPayment()
    {
        (await _sut.TryMarkAppliedAsync(999, NOW)).Should().BeFalse();
    }

    [Fact]
    public async Task ListPaymentsToReconcileAsync_ShouldReturnOnlyOpenPaymentsSyncedBeforeTheCut_OldestFirst()
    {
        var never = AddPayment(lastSyncedAt: null);
        var old = AddPayment(status: PaymentStatus.Overdue, lastSyncedAt: NOW.AddMinutes(-30));
        AddPayment(lastSyncedAt: NOW.AddMinutes(-1));
        AddPayment(status: PaymentStatus.Confirmed, lastSyncedAt: NOW.AddHours(-1));
        AddPayment(providerId: null);

        var list = await _sut.ListPaymentsToReconcileAsync(NOW.AddMinutes(-5), 10);

        list.Select(p => p.PaymentId).Should().BeEquivalentTo(new[] { old.PaymentId, never.PaymentId });
        (await _sut.ListPaymentsToReconcileAsync(NOW.AddMinutes(-5), 1)).Should().HaveCount(1);
    }

    [Fact]
    public async Task SavedCard_ShouldBeOnePerCompany_AndReplacedOnUpsert()
    {
        await _sut.UpsertSavedCardAsync(NewCard("VISA", "4242"));
        await _sut.UpsertSavedCardAsync(NewCard("MASTERCARD", "8829"));

        _context.CompanySavedCards.Should().ContainSingle();
        var card = await _sut.GetSavedCardAsync(COMPANY);
        card!.Brand.Should().Be("MASTERCARD");
        card.Last4.Should().Be("8829");
        card.ToString().Should().NotContain("enc");

        (await _sut.DeleteSavedCardAsync(COMPANY)).Should().BeTrue();
        (await _sut.DeleteSavedCardAsync(COMPANY)).Should().BeFalse();
        (await _sut.GetSavedCardAsync(COMPANY)).Should().BeNull();
    }

    [Fact]
    public async Task TryStartDailyRunAsync_ShouldStartOncePerDay()
    {
        var day = new DateOnly(2026, 12, 10);

        var first = await _sut.TryStartDailyRunAsync(day, NOW);
        var second = await _sut.TryStartDailyRunAsync(day, NOW.AddMinutes(1));
        var nextDay = await _sut.TryStartDailyRunAsync(day.AddDays(1), NOW.AddDays(1));

        first.Should().NotBeNull();
        second.Should().BeNull("outra réplica já começou a rodada do dia");
        nextDay.Should().NotBeNull();

        first!.ItemsChecked = 3;
        first.FinishedAt = NOW.AddMinutes(2);
        await _sut.SaveReconciliationRunAsync(first);
        (await _context.PaymentReconciliationRuns.AsNoTracking().SingleAsync(r => r.RunDate == day)).ItemsChecked.Should().Be(3);
    }

    private static CompanySavedCard NewCard(string brand, string last4) => new()
    {
        CompanyId = COMPANY, ProviderCustomerId = "cus_1", TokenEncrypted = "enc-token", Brand = brand, Last4 = last4,
        CreatedAt = NOW, UpdatedAt = NOW
    };
}
