using FluentAssertions;
using Moq;
using Pontua.API.Controllers;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.DTO.Billing;
using Pontua.DTO.Payments;
using Pontua.DTO.Plans;
using Pontua.Tests.Domain.Support;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using System.Security.Claims;
using System.Text.Json;

namespace Pontua.Tests.Domain;

/// <summary>
/// Troca de plano com pagamento real (005, US1 / T017): porta de pagamento mockada no modo <c>sandbox</c>. As regras da
/// 004 com o simulado continuam em <see cref="SubscriptionServiceTests"/>.
/// </summary>
public class SubscriptionServicePaymentTests
{
    private const long COMPANY = PlanFixture.COMPANY;
    private const long OWNER = PlanFixture.OWNER_USER;
    private const long EMPLOYEE = PlanFixture.EMPLOYEE_USER;
    private static readonly DateTime START = PlanFixture.START;

    private readonly PlanFixture _plan = new PlanFixture().WithProvider();
    private SubscriptionService Sut => _plan.Service;
    private CompanySubscription Subscription => _plan.Subscription;

    private static PlanChangeInsertInfo Change(string plan, string? period = "monthly", string? method = "pix") =>
        new() { Plan = plan, BillingPeriod = period, PaymentMethod = method };

    [Fact]
    public async Task ChangeAsync_ShouldRequireBillingProfile_BeforeCallingTheProvider()
    {
        var act = () => Sut.ChangeAsync(COMPANY, OWNER, Change("team"));

        var error = (await act.Should().ThrowAsync<BillingProfileRequiredException>()).Which;
        error.Code.Should().Be("billing_profile_required");
        _plan.Charges.Should().BeEmpty();
        _plan.CustomerRequests.Should().BeEmpty();
        _plan.Payments.Should().BeEmpty();
        Subscription.Plan.Should().Be(PlanCode.Free);
    }

    [Theory]
    [InlineData(null, "Informe o meio de pagamento: pix, boleto ou creditCard.")]
    [InlineData("dinheiro", "Meio de pagamento inválido. Use pix, boleto ou creditCard.")]
    public async Task ChangeAsync_ShouldRequireAValidPaymentMethod_OnImmediateChanges(string? method, string message)
    {
        _plan.WithProfile();

        var act = () => Sut.ChangeAsync(COMPANY, OWNER, Change("team", method: method));

        (await act.Should().ThrowAsync<ValidationException>()).Which.Errors
            .Should().ContainSingle(e => e.Field == "paymentMethod" && e.Message == message);
        _plan.Charges.Should().BeEmpty();
    }

    [Fact]
    public async Task ChangeAsync_ShouldCreateSubscriptionAndPendingPayment_WithoutChangingThePlan()
    {
        _plan.WithProfile();

        var result = await Sut.ChangeAsync(COMPANY, OWNER, Change("team"));

        result.Result.Should().Be("pending");
        Subscription.Plan.Should().Be(PlanCode.Free, "o plano só muda na confirmação (FR-005)");
        _plan.Charges.Should().ContainSingle(c => c.CustomerId == "cus_1" && c.Plan == "team" && c.BillingPeriod == "monthly"
            && c.AmountCents == 3990 && c.Method == "pix" && c.NextDueDate == new DateOnly(2026, 12, 2) && c.CompanyId == COMPANY);
        var payment = _plan.Payments.Single();
        payment.Should().Match<Payment>(p => p.Kind == PaymentKind.Contract && p.Status == PaymentStatus.Pending
            && p.Plan == PlanCode.Team && p.BillingPeriod == BillingPeriod.Monthly && p.AmountCents == 3990
            && p.Method == PaymentMethod.Pix && p.ProviderPaymentId == "pay_1" && p.ProviderSubscriptionId == "sub_1"
            && p.CreatedByUserId == OWNER && p.LastSyncedAt == START && p.PeriodStart == null);
        result.Payment.Should().BeEquivalentTo(new PaymentInfo
        {
            PaymentId = 1, Kind = "contract", Plan = "team", BillingPeriod = "monthly", AmountCents = 3990, Method = "pix",
            Status = "pending", DueDate = new DateOnly(2026, 12, 2), InvoiceUrl = "https://sandbox.asaas.com/i/1"
        });
        result.Overview.PaymentMode.Should().Be("sandbox");
        result.Overview.PendingPayment!.PaymentId.Should().Be(1);
        result.Overview.BillingProfileComplete.Should().BeTrue();
        result.Overview.Limits.MaxTeams.Should().Be(0, "enquanto aguarda, valem os limites do plano atual");
        _plan.Changes.Should().BeEmpty("o histórico registra a troca na confirmação");
        _plan.Commits.Should().Be(1);
    }

    [Fact]
    public async Task ChangeAsync_ShouldBeChange_WhenUpgradingBetweenPaidPlans()
    {
        _plan.WithProfile("cus_9");
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START.AddDays(-5));

        await Sut.ChangeAsync(COMPANY, OWNER, Change("business", method: "creditCard"));

        _plan.Payments.Single().Should().Match<Payment>(p => p.Kind == PaymentKind.Change && p.Method == PaymentMethod.CreditCard);
        _plan.CustomerRequests.Should().BeEmpty("o cliente já existe no provedor");
        Subscription.Plan.Should().Be(PlanCode.Team);
    }

    [Fact]
    public async Task ChangeAsync_ShouldDueBoletoIn3BusinessDays()
    {
        // 2026-12-02 é quarta: quinta, sexta e segunda → 2026-12-07.
        _plan.WithProfile();

        await Sut.ChangeAsync(COMPANY, OWNER, Change("team", method: "boleto"));

        _plan.Charges.Single().NextDueDate.Should().Be(new DateOnly(2026, 12, 7));
    }

    [Fact]
    public async Task ChangeAsync_ShouldReturn503AndWriteNothing_WhenTheProviderFails()
    {
        _plan.WithProfile("cus_1");
        var previous = _plan.AddPayment();
        _plan.CreateFails = true;

        var act = () => Sut.ChangeAsync(COMPANY, OWNER, Change("business"));

        (await act.Should().ThrowAsync<PaymentGatewayException>()).Which.Code.Should().Be("payment_gateway_unavailable");
        _plan.Payments.Should().ContainSingle().Which.Should().BeSameAs(previous);
        previous.Status.Should().Be(PaymentStatus.Pending, "a tentativa anterior segue intacta");
        _plan.Commits.Should().Be(0);
        _plan.CanceledSubscriptions.Should().BeEmpty();
    }

    [Fact]
    public async Task ChangeAsync_ShouldCancelTheCreatedSubscription_WhenRecordingFails()
    {
        _plan.WithProfile("cus_1");
        _plan.FailPaymentInsert = true;

        var act = () => Sut.ChangeAsync(COMPANY, OWNER, Change("team"));

        await act.Should().ThrowAsync<InvalidOperationException>();
        _plan.CanceledSubscriptions.Should().Equal("sub_1");
        _plan.Rollbacks.Should().Be(1);
        Subscription.Plan.Should().Be(PlanCode.Free);
    }

    [Fact]
    public async Task ChangeAsync_ShouldCancelThePendingAttempt_BeforeCreatingTheNewOne()
    {
        _plan.WithProfile("cus_1");
        var previous = _plan.AddPayment(plan: PlanCode.Team);

        await Sut.ChangeAsync(COMPANY, OWNER, Change("unlimited", "yearly", "boleto"));

        previous.Status.Should().Be(PaymentStatus.Canceled);
        previous.FailureReason.Should().Be(SubscriptionService.REPLACED_REASON);
        _plan.CanceledSubscriptions.Should().Equal("sub_old1");
        _plan.Payments.Count(p => p.IsChangeAttempt && p.Status == PaymentStatus.Pending).Should().Be(1);
        _plan.Payments.Last().Plan.Should().Be(PlanCode.Unlimited);
    }

    [Fact]
    public async Task ChangeAsync_ShouldThrowPaymentDeclined_AndKeepThePreviousAttempt_WhenCardIsDeclined()
    {
        _plan.WithProfile("cus_1");
        var previous = _plan.AddPayment();
        _plan.CreateStatus = GatewayCodes.STATUS_DECLINED;

        var act = () => Sut.ChangeAsync(COMPANY, OWNER, Change("business", method: "creditCard"));

        var error = (await act.Should().ThrowAsync<PlanLimitException>()).Which;
        error.Code.Should().Be("payment_declined");
        Subscription.Plan.Should().Be(PlanCode.Free);
        previous.Status.Should().Be(PaymentStatus.Pending);
        var declined = _plan.Payments.Last();
        declined.Status.Should().Be(PaymentStatus.Declined);
        _plan.Changes.Should().ContainSingle(c => c.Kind == PlanChangeKind.Upgrade && c.PaymentResult == PaymentResult.Declined
            && c.PaymentId == declined.PaymentId);
        _plan.CanceledSubscriptions.Should().Equal("sub_1");
    }

    [Fact]
    public async Task ChangeAsync_ShouldApplyAtOnce_WhenTheProviderConfirmsSynchronously_AndCancelTheOldSubscription()
    {
        _plan.WithProfile("cus_1");
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START.AddDays(-10));
        Subscription.ProviderSubscriptionId = "sub_prev";
        _plan.CreateStatus = GatewayCodes.STATUS_CONFIRMED;

        var result = await Sut.ChangeAsync(COMPANY, OWNER, Change("business", method: "creditCard"));

        result.Result.Should().Be("applied");
        result.Payment.Should().BeNull();
        Subscription.Plan.Should().Be(PlanCode.Business);
        Subscription.CurrentPeriodStart.Should().Be(START);
        Subscription.ProviderSubscriptionId.Should().Be("sub_1");
        Subscription.PaymentMethod.Should().Be(PaymentMethod.CreditCard);
        _plan.CanceledSubscriptions.Should().Equal("sub_prev");
        _plan.Changes.Should().ContainSingle(c => c.Kind == PlanChangeKind.Upgrade && c.PaymentResult == PaymentResult.Approved
            && c.PaymentId == 1 && c.PaymentReference == "pay_1");
    }

    [Fact]
    public async Task ChangeAsync_ShouldSchedule_WithoutCallingTheProvider_WhenDowngrading()
    {
        _plan.OnPlan(PlanCode.Business, BillingPeriod.Monthly);

        var result = await Sut.ChangeAsync(COMPANY, OWNER, Change("team", method: null));

        result.Result.Should().Be("scheduled");
        Subscription.ScheduledPlan.Should().Be(PlanCode.Team);
        _plan.Charges.Should().BeEmpty();
        _plan.CustomerRequests.Should().BeEmpty();
    }

    [Fact]
    public async Task ChangeAsync_ShouldRefuseSamePlan_WithoutCallingTheProvider()
    {
        _plan.WithProfile("cus_1");
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly);

        var act = () => Sut.ChangeAsync(COMPANY, OWNER, Change("team"));

        await act.Should().ThrowAsync<ValidationException>().WithMessage("Este já é o seu plano.");
        _plan.Charges.Should().BeEmpty();
    }

    [Fact]
    public async Task ChangeAsync_ShouldBeForbidden_ForNonOwners()
    {
        _plan.WithProfile("cus_1");

        await FluentActions.Awaiting(() => Sut.ChangeAsync(COMPANY, EMPLOYEE, Change("team"))).Should().ThrowAsync<ForbiddenException>();
        _plan.Charges.Should().BeEmpty();
    }

    [Fact]
    public async Task ChangeAsync_WithSimulatedProvider_ShouldApplyAndRecordAConfirmedPayment()
    {
        var plan = new PlanFixture();

        var result = await plan.Service.ChangeAsync(COMPANY, OWNER, Change("team", method: "boleto"));

        result.Result.Should().Be("applied");
        plan.Subscription.Plan.Should().Be(PlanCode.Team);
        plan.Payments.Single().Should().Match<Payment>(p => p.Status == PaymentStatus.Confirmed && p.Method == PaymentMethod.Boleto
            && p.PeriodStart == START && p.ConfirmedAt == START);
        plan.Changes.Single().PaymentId.Should().Be(1);
        plan.CustomerRequests.Should().BeEmpty("o simulado não exige dados de cobrança");
    }

    [Fact]
    public async Task GetOverviewAsync_ShouldHidePaymentDataFromNonOwners()
    {
        _plan.WithProfile();
        _plan.AddPayment();

        var employee = await Sut.GetOverviewAsync(COMPANY, EMPLOYEE);
        var owner = await Sut.GetOverviewAsync(COMPANY, OWNER);

        employee.PendingPayment.Should().BeNull();
        employee.BillingProfileComplete.Should().BeFalse();
        owner.PendingPayment!.Status.Should().Be("pending");
        owner.BillingProfileComplete.Should().BeTrue();
        owner.Subscription.PaymentMethod.Should().BeNull();
        owner.Subscription.Blocked.Should().BeNull();
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldExposeBlocked()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly);
        Subscription.BlockedAt = START;

        (await Sut.GetSummaryAsync(COMPANY)).Blocked.Should().BeTrue();
        (await Sut.GetOverviewAsync(COMPANY, OWNER)).Subscription.Blocked!.Since.Should().Be(new DateOnly(2026, 12, 2));
    }

    // ---------- Resumo do plano: pendingPayment (006, T004) ----------

    [Theory]
    [InlineData(PaymentKind.Contract, PaymentStatus.Pending, "pending")]
    [InlineData(PaymentKind.Contract, PaymentStatus.Overdue, "overdue")]
    [InlineData(PaymentKind.Change, PaymentStatus.Pending, "pending")]
    [InlineData(PaymentKind.Change, PaymentStatus.Overdue, "overdue")]
    public async Task GetSummaryAsync_ShouldFillPendingPayment_ForTheOwner_WhenAChangeAttemptIsOpen(
        PaymentKind kind, PaymentStatus status, string expected)
    {
        _plan.AddPayment(kind, status, PlanCode.Business, BillingPeriod.Yearly);

        var summary = await Sut.GetSummaryAsync(COMPANY, isOwner: true);

        summary.PendingPayment.Should().BeEquivalentTo(new PendingPaymentSummaryInfo
        {
            Plan = "business", BillingPeriod = "yearly", Status = expected
        });
        _plan.Billing.Verify(r => r.GetOpenChangeAttemptAsync(COMPANY), Times.Once);
        _plan.Gateway.Verify(g => g.GetPaymentAsync(It.IsAny<string>()), Times.Never, "lê do banco, sem chamar o Asaas");
    }

    [Theory]
    [InlineData(PaymentStatus.Confirmed)]
    [InlineData(PaymentStatus.Canceled)]
    [InlineData(PaymentStatus.Declined)]
    [InlineData(PaymentStatus.Refunded)]
    public async Task GetSummaryAsync_ShouldNotFillPendingPayment_WhenTheChangeAttemptIsClosed(PaymentStatus status)
    {
        _plan.AddPayment(PaymentKind.Contract, status, PlanCode.Business, BillingPeriod.Yearly);

        (await Sut.GetSummaryAsync(COMPANY, isOwner: true)).PendingPayment.Should().BeNull();
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldNotFillPendingPayment_ForMembersThatAreNotTheOwner()
    {
        _plan.AddPayment(PaymentKind.Contract, PaymentStatus.Pending, PlanCode.Business, BillingPeriod.Yearly);

        (await Sut.GetSummaryAsync(COMPANY)).PendingPayment.Should().BeNull();
        (await Sut.GetSummaryAsync(COMPANY, isOwner: false)).PendingPayment.Should().BeNull();
        _plan.Billing.Verify(r => r.GetOpenChangeAttemptAsync(It.IsAny<long>()), Times.Never);
    }

    [Theory]
    [InlineData(PaymentStatus.Pending)]
    [InlineData(PaymentStatus.Overdue)]
    public async Task GetSummaryAsync_ShouldNotFillPendingPayment_ForAnOpenRenewal(PaymentStatus status)
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly);
        _plan.AddPayment(PaymentKind.Renewal, status);

        (await Sut.GetSummaryAsync(COMPANY, isOwner: true)).PendingPayment.Should().BeNull();
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldReturnTheMostRecentOpenChangeAttempt()
    {
        _plan.AddPayment(PaymentKind.Contract, PaymentStatus.Overdue, PlanCode.Team, BillingPeriod.Monthly);
        _plan.Now = START.AddMinutes(5);
        _plan.AddPayment(PaymentKind.Contract, PaymentStatus.Pending, PlanCode.Unlimited, BillingPeriod.Yearly);

        var pending = (await Sut.GetSummaryAsync(COMPANY, isOwner: true)).PendingPayment;

        pending!.Plan.Should().Be("unlimited");
        pending.Status.Should().Be("pending");
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldAlwaysSerializePendingPayment_InCamelCase()
    {
        _plan.AddPayment(PaymentKind.Contract, PaymentStatus.Pending, PlanCode.Business, BillingPeriod.Yearly);

        JsonSerializer.Serialize(await Sut.GetSummaryAsync(COMPANY, isOwner: true)).Should()
            .Contain("\"pendingPayment\":{\"plan\":\"business\",\"billingPeriod\":\"yearly\",\"status\":\"pending\"}");
        JsonSerializer.Serialize(await Sut.GetSummaryAsync(COMPANY)).Should().Contain("\"pendingPayment\":null");
    }

    [Fact]
    public async Task EnsureCurrentAsync_WithProvider_ShouldNotChargeOnTurnover()
    {
        // US2 completa a virada com o provedor real; nesta rodada ela não cobra nem muda nada.
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START);
        _plan.Now = START.AddMonths(1).AddDays(1);

        await Sut.GetSummaryAsync(COMPANY);

        _plan.Charges.Should().BeEmpty();
        _plan.Changes.Should().BeEmpty();
        Subscription.Plan.Should().Be(PlanCode.Team);
    }

    // ---------- PlanController: 202 na pendente ----------

    [Fact]
    public async Task PlanController_ShouldReturn202_WhenPending_And200_WhenApplied()
    {
        var service = new Mock<ISubscriptionService>();
        var events = new Mock<IPaymentEventService>();
        var controller = new PlanController(service.Object, events.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("sub", OWNER.ToString()) }, "test"))
                }
            }
        };
        service.SetupSequence(s => s.ChangeAsync(COMPANY, OWNER, It.IsAny<PlanChangeInsertInfo>()))
            .ReturnsAsync(new PlanChangeResult { Result = "pending", Payment = new PaymentInfo { PaymentId = 1 } })
            .ReturnsAsync(new PlanChangeResult { Result = "applied" });

        var pending = await controller.Change(COMPANY, Change("team"));
        var applied = await controller.Change(COMPANY, Change("team"));

        pending.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(202);
        applied.Should().BeOfType<OkObjectResult>();
    }
}
