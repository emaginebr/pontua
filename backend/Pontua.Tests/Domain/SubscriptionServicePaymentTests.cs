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
/// Troca de plano com pagamento real (005, US1 / T017; 008, US1 / T019 — cartão no próprio Pontua): porta de pagamento
/// mockada no modo <c>sandbox</c>. As regras da 004 com o simulado continuam em <see cref="SubscriptionServiceTests"/>.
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

    private static PlanChangeInsertInfo CardChange(string plan, string? period = "monthly", string number = "4111111111111111") =>
        new() { Plan = plan, BillingPeriod = period, Payment = PlanFixture.Card(number) };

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
            PaymentId = 1, Kind = "contract", Plan = "team", BillingPeriod = "monthly", ListAmountCents = 3990, AmountCents = 3990,
            Method = "pix", Status = "pending", DueDate = new DateOnly(2026, 12, 2), CanCancel = true
        });
        result.Overview!.PaymentMode.Should().Be("sandbox");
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

        await Sut.ChangeAsync(COMPANY, OWNER, Change("business", method: "boleto"));

        _plan.Payments.Single().Should().Match<Payment>(p => p.Kind == PaymentKind.Change && p.Method == PaymentMethod.Boleto);
        _plan.CustomerRequests.Should().BeEmpty("o cliente já existe no provedor");
        Subscription.Plan.Should().Be(PlanCode.Team);
    }

    [Fact]
    public async Task ChangeAsync_ShouldDueBoletoIn3Days_InBrasilia()
    {
        // 008 (Payments:BoletoDueDays = 3, dias corridos): 2026-12-02 em Brasília → 2026-12-05.
        _plan.WithProfile();

        await Sut.ChangeAsync(COMPANY, OWNER, Change("team", method: "boleto"));

        _plan.Charges.Single().NextDueDate.Should().Be(new DateOnly(2026, 12, 5));
    }

    [Fact]
    public async Task ChangeAsync_ShouldReturn503AndWriteNothing_WhenTheProviderFails()
    {
        _plan.WithProfile("cus_1");
        var previous = _plan.AddPayment();
        _plan.CreateFails = true;

        var act = () => Sut.ChangeAsync(COMPANY, OWNER, Change("business"));

        (await act.Should().ThrowAsync<PaymentUnavailableException>()).Which.Code.Should().Be("payment_unavailable");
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
        _plan.Gateway.Verify(g => g.GetPaymentAsync(It.IsAny<string>()), Times.Never, "lê do banco, sem chamar o provedor");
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
            .ReturnsAsync(new PaymentCheckoutResult { Result = "pending", Payment = new PaymentDetailInfo { PaymentId = 1 } })
            .ReturnsAsync(new PaymentCheckoutResult { Result = "applied" });

        var pending = await controller.Change(COMPANY, Change("team"));
        var applied = await controller.Change(COMPANY, Change("team"));

        pending.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(202);
        applied.Should().BeOfType<OkObjectResult>();
    }

    // ---------- 008, US1 (T019): cartão no próprio Pontua ----------

    private void OnPaidTeam()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START.AddDays(-10));
        Subscription.ProviderSubscriptionId = "sub_prev";
        Subscription.PaymentMethod = PaymentMethod.Pix;
    }

    private static PaymentMethodInsertInfo CardMethod()
    {
        var card = PlanFixture.Card();
        return new PaymentMethodInsertInfo { Method = card.Method, CreditCard = card.CreditCard, CreditCardHolder = card.CreditCardHolder };
    }

    [Fact]
    public async Task Card_Approved_ShouldApplyInTheSameRequest_ThroughTheSinglePoint()
    {
        _plan.WithProfile("cus_1");
        OnPaidTeam();

        var result = await Sut.ChangeAsync(COMPANY, OWNER, CardChange("business"));

        result.Result.Should().Be(PlanCodes.RESULT_APPLIED);
        result.Payment!.Status.Should().Be("confirmed");
        result.Overview!.Subscription.Plan.Should().Be("business");
        Subscription.Plan.Should().Be(PlanCode.Business);
        Subscription.ProviderSubscriptionId.Should().Be("sub_1");
        Subscription.PaymentMethod.Should().Be(PaymentMethod.CreditCard);
        Subscription.CardBrand.Should().Be("VISA");
        Subscription.CardLast4.Should().Be("4242");
        var payment = _plan.Payments.Single();
        payment.Should().Match<Payment>(p => p.Kind == PaymentKind.Change && p.Method == PaymentMethod.CreditCard
            && p.Status == PaymentStatus.Confirmed && p.AppliedAt == START && p.ProviderPaymentId == "pay_1"
            && p.ProviderSubscriptionId == "sub_1" && p.CardLast4 == "4242");
        _plan.MarkAppliedCalls.Should().Be(1);
        _plan.RemoteQueries.Should().Be(1, "o ponto único relê a cobrança no provedor");
        _plan.CanceledSubscriptions.Should().Equal("sub_prev");
        _plan.Changes.Should().ContainSingle(c => c.Kind == PlanChangeKind.Upgrade && c.PaymentResult == PaymentResult.Approved
            && c.PaymentId == payment.PaymentId);
    }

    [Fact]
    public async Task Card_ShouldSendTheBuyerIp_AndTheBillingProfileAsHolder()
    {
        _plan.WithProfile("cus_1");

        await Sut.ChangeAsync(COMPANY, OWNER, CardChange("team"));

        var request = _plan.Charges.Single();
        request.Method.Should().Be(GatewayCodes.METHOD_CREDIT_CARD);
        request.AmountCents.Should().Be(3990);
        request.NextDueDate.Should().Be(new DateOnly(2026, 12, 2));
        request.Card!.RemoteIp.Should().Be(PlanFixture.CLIENT_IP);
        request.Card.Holder!.CpfCnpj.Should().Be(PlanFixture.VALID_CNPJ);
        request.Card.CreditCard!.Number.Should().Be("4111111111111111");
    }

    [Fact]
    public async Task Card_Refused_ShouldDeclineTheAttempt_Return402WithIt_AndKeepThePlan()
    {
        _plan.WithProfile("cus_1");
        OnPaidTeam();
        _plan.CardOutcome = GatewayCardOutcome.Refused;

        var act = () => Sut.ChangeAsync(COMPANY, OWNER, CardChange("business"));

        var error = (await act.Should().ThrowAsync<PaymentRefusedException>()).Which;
        error.Code.Should().Be("payment_refused");
        error.Message.Should().Be(PaymentRefusedException.CARD_MESSAGE);
        error.Payment!.Status.Should().Be("declined");
        var attempt = _plan.Payments.Single();
        attempt.Status.Should().Be(PaymentStatus.Declined);
        attempt.FailureReason.Should().Be(SubscriptionService.CARD_REFUSED_REASON);
        Subscription.Plan.Should().Be(PlanCode.Team);
        Subscription.ProviderSubscriptionId.Should().Be("sub_prev");
        _plan.Changes.Should().ContainSingle(c => c.PaymentResult == PaymentResult.Declined && c.PaymentId == attempt.PaymentId);
        _plan.CanceledSubscriptions.Should().BeEmpty("a assinatura não foi criada no provedor");
    }

    [Fact]
    public async Task Card_RejectedData_ShouldCancelTheAttempt_WithCardInvalid_AndNotRetry()
    {
        _plan.WithProfile("cus_1");
        _plan.CardOutcome = GatewayCardOutcome.Invalid;

        var act = () => Sut.ChangeAsync(COMPANY, OWNER, CardChange("team"));

        (await act.Should().ThrowAsync<CardInvalidException>()).Which.Code.Should().Be("card_invalid");
        _plan.Charges.Should().ContainSingle("nunca reenviado");
        _plan.Payments.Single().Should().Match<Payment>(p => p.Status == PaymentStatus.Canceled
            && p.FailureReason == SubscriptionService.CARD_INVALID_REASON);
        Subscription.Plan.Should().Be(PlanCode.Free);
    }

    [Fact]
    public async Task Card_ProviderUnavailable_ShouldCancelTheAttempt_AndReturn503()
    {
        _plan.WithProfile("cus_1");
        _plan.CreateFails = true;

        var act = () => Sut.ChangeAsync(COMPANY, OWNER, CardChange("team"));

        (await act.Should().ThrowAsync<PaymentUnavailableException>()).Which.Code.Should().Be("payment_unavailable");
        _plan.Payments.Single().Status.Should().Be(PaymentStatus.Canceled);
        _plan.Payments.Count(p => p.IsOpen).Should().Be(0, "nada fica pendente");
        Subscription.Plan.Should().Be(PlanCode.Free);
    }

    [Fact]
    public async Task Card_InAnalysis_ShouldReturnPending_WithoutChangingThePlan()
    {
        _plan.WithProfile("cus_1");
        _plan.CardOutcome = GatewayCardOutcome.Pending;

        var result = await Sut.ChangeAsync(COMPANY, OWNER, CardChange("team"));

        result.Result.Should().Be(PlanCodes.RESULT_PENDING);
        result.Payment!.Status.Should().Be("pending");
        _plan.Payments.Single().Should().Match<Payment>(p => p.Status == PaymentStatus.Pending && p.ProviderPaymentId == "pay_1"
            && p.ProviderSubscriptionId == "sub_1" && p.AppliedAt == null);
        Subscription.Plan.Should().Be(PlanCode.Free);
        _plan.MarkAppliedCalls.Should().Be(0);
    }

    [Fact]
    public async Task Card_ShouldCancelTheOrphanSubscription_AndRefund_WhenLinkingTheChargeFails()
    {
        _plan.WithProfile("cus_1");
        _plan.Billing.Setup(r => r.UpdatePaymentAsync(It.Is<Payment>(p => p.ProviderPaymentId == "pay_1")))
            .ThrowsAsync(new InvalidOperationException("Falha simulada ao gravar."));

        var act = () => Sut.ChangeAsync(COMPANY, OWNER, CardChange("team"));

        await act.Should().ThrowAsync<InvalidOperationException>();
        _plan.CanceledSubscriptions.Should().Equal("sub_1");
        _plan.Refunds.Should().Equal("pay_1");
        Subscription.Plan.Should().Be(PlanCode.Free);
    }

    [Fact]
    public async Task Card_InvalidData_ShouldFailOnThePaymentFields_BeforeCallingTheProvider()
    {
        _plan.WithProfile("cus_1");

        var act = () => Sut.ChangeAsync(COMPANY, OWNER, CardChange("team", number: "4111111111111112"));

        (await act.Should().ThrowAsync<ValidationException>()).Which.Errors
            .Should().Contain(e => e.Field == "payment.creditCard.number");
        _plan.Charges.Should().BeEmpty();
        _plan.Payments.Should().BeEmpty();
    }

    [Fact]
    public async Task Card_SavedCard_ShouldBeUnavailable_UntilEnabled()
    {
        _plan.WithProfile("cus_1");
        var info = new PlanChangeInsertInfo
        {
            Plan = "team", BillingPeriod = "monthly",
            Payment = new PaymentInsertInfo { Method = PaymentInsertInfo.METHOD_CREDIT_CARD, UseSavedCard = true }
        };

        var act = () => Sut.ChangeAsync(COMPANY, OWNER, info);

        (await act.Should().ThrowAsync<SavedCardUnavailableException>()).Which.Code.Should().Be("saved_card_unavailable");
        _plan.Charges.Should().BeEmpty();
    }

    [Fact]
    public async Task Card_PaymentBlockWithPix_ShouldKeepThePixFlow()
    {
        _plan.WithProfile("cus_1");
        var info = new PlanChangeInsertInfo { Plan = "team", BillingPeriod = "monthly", Payment = new PaymentInsertInfo { Method = "pix" } };

        var result = await Sut.ChangeAsync(COMPANY, OWNER, info);

        result.Result.Should().Be(PlanCodes.RESULT_PENDING);
        result.Payment!.Pix!.CopyPaste.Should().Be("00020126-pix");
        _plan.Charges.Single().Card.Should().BeNull();
    }

    [Fact]
    public async Task PayAsync_OverdueRenewalWithCard_ShouldUnblock()
    {
        _plan.WithProfile("cus_1");
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START);
        Subscription.ProviderSubscriptionId = "sub_cur";
        Subscription.PaymentMethod = PaymentMethod.Pix;
        var end = START.AddMonths(1);
        var renewal = _plan.AddPayment(kind: PaymentKind.Renewal);
        renewal.ProviderSubscriptionId = "sub_cur";
        renewal.CreatedByUserId = null;
        renewal.PeriodStart = end;
        renewal.PeriodEnd = end.AddMonths(1);
        _plan.Now = end.AddDays(1);
        await _plan.ApplyRemoteAsync(renewal.ProviderPaymentId!, GatewayCodes.STATUS_OVERDUE);
        Subscription.IsBlocked.Should().BeTrue();
        _plan.RemoteStatusById.Clear();
        _plan.Now = end.AddDays(3);

        var result = await _plan.BillingService.PayAsync(COMPANY, OWNER, renewal.PaymentId, PlanFixture.Card());

        result.Result.Should().Be(PlanCodes.RESULT_APPLIED);
        result.Payment!.Status.Should().Be("confirmed");
        Subscription.IsBlocked.Should().BeFalse();
        Subscription.CurrentPeriodStart.Should().Be(end);
        renewal.Method.Should().Be(PaymentMethod.CreditCard);
        renewal.CardLast4.Should().Be("4242");
        renewal.AppliedAt.Should().NotBeNull();
        _plan.CardPayments.Should().ContainSingle(c => c.PaymentId == renewal.ProviderPaymentId && c.Card.RemoteIp == PlanFixture.CLIENT_IP);
    }

    [Fact]
    public async Task PayAsync_ShouldRefuseChangeAttempts()
    {
        _plan.WithProfile("cus_1");
        var attempt = _plan.AddPayment();

        var act = () => _plan.BillingService.PayAsync(COMPANY, OWNER, attempt.PaymentId, PlanFixture.Card());

        (await act.Should().ThrowAsync<PaymentNotPayableException>()).Which.Code.Should().Be("payment_not_payable");
        _plan.CardPayments.Should().BeEmpty();
    }

    [Fact]
    public async Task PayAsync_RefusedCard_ShouldReturn402_AndKeepTheRenewalOpen()
    {
        _plan.WithProfile("cus_1");
        OnPaidTeam();
        var renewal = _plan.AddPayment(kind: PaymentKind.Renewal);
        _plan.CardOutcome = GatewayCardOutcome.Refused;

        var act = () => _plan.BillingService.PayAsync(COMPANY, OWNER, renewal.PaymentId, PlanFixture.Card());

        (await act.Should().ThrowAsync<PaymentRefusedException>()).Which.Payment!.PaymentId.Should().Be(renewal.PaymentId);
        renewal.Status.Should().Be(PaymentStatus.Pending);
    }

    [Fact]
    public async Task PayAsync_WithPix_ShouldReturnTheInstructionsOfTheSamePayment()
    {
        _plan.WithProfile("cus_1");
        OnPaidTeam();
        var renewal = _plan.AddPayment(kind: PaymentKind.Renewal);

        var result = await _plan.BillingService.PayAsync(COMPANY, OWNER, renewal.PaymentId, new PaymentInsertInfo { Method = "pix" });

        result.Result.Should().Be(PlanCodes.RESULT_PENDING);
        result.Payment!.PaymentId.Should().Be(renewal.PaymentId);
        result.Payment.Pix!.CopyPaste.Should().Be("00020126-pix");
        _plan.CardPayments.Should().BeEmpty();
    }

    [Fact]
    public async Task ChangePaymentMethod_WithCard_ShouldSwapTheRenewalCard_AndStoreBrandAndLast4()
    {
        _plan.WithProfile("cus_1");
        OnPaidTeam();

        await Sut.ChangePaymentMethodAsync(COMPANY, OWNER, CardMethod());

        _plan.CardUpdates.Should().ContainSingle(u => u.SubscriptionId == "sub_prev" && u.Card.RemoteIp == PlanFixture.CLIENT_IP);
        Subscription.PaymentMethod.Should().Be(PaymentMethod.CreditCard);
        Subscription.CardBrand.Should().Be("VISA");
        Subscription.CardLast4.Should().Be("4242");
    }

    [Fact]
    public async Task ChangePaymentMethod_WithRefusedCard_ShouldReturn402_AndKeepTheMethod()
    {
        _plan.WithProfile("cus_1");
        OnPaidTeam();
        _plan.CardOutcome = GatewayCardOutcome.Refused;

        var act = () => Sut.ChangePaymentMethodAsync(COMPANY, OWNER, CardMethod());

        await act.Should().ThrowAsync<PaymentRefusedException>();
        Subscription.PaymentMethod.Should().Be(PaymentMethod.Pix);
        Subscription.CardLast4.Should().BeNull();
    }

    [Fact]
    public async Task ChangePaymentMethod_ShouldAcceptTheLegacyField()
    {
        OnPaidTeam();

        await Sut.ChangePaymentMethodAsync(COMPANY, OWNER, new PaymentMethodInsertInfo { PaymentMethod = "boleto" });

        Subscription.PaymentMethod.Should().Be(PaymentMethod.Boleto);
        _plan.SubscriptionUpdates.Should().ContainSingle(u => u.SubscriptionId == "sub_prev" && u.Update.Method == "boleto");
    }

    // ---------- 008, US7 (T058): crédito proporcional ----------

    /// <summary>
    /// Equipe mensal pago (R$ 39,90) desde 22/11 (Brasília) até 22/12 = 30 dias; troca em 02/12 → 11 dias usados, 19
    /// restantes → crédito floor(3990 × 19 ÷ 30) = 2527; Empresa mensal 9990 − 2527 = 7463.
    /// </summary>
    private Payment OnPaidTeamWithOpeningPayment()
    {
        OnPaidTeam();
        var opening = _plan.AddPayment(kind: PaymentKind.Contract, status: PaymentStatus.Confirmed);
        opening.PeriodStart = Subscription.CurrentPeriodStart;
        opening.PeriodEnd = Subscription.CurrentPeriodEnd;
        opening.ProviderSubscriptionId = "sub_prev";
        return opening;
    }

    [Fact]
    public async Task Proration_Pix_ShouldCreateTheSubscriptionWithTheNetValue_AndRecordListCreditAndAmount()
    {
        _plan.WithProfile("cus_1");
        OnPaidTeamWithOpeningPayment();

        await Sut.ChangeAsync(COMPANY, OWNER, Change("business"));

        _plan.Charges.Single().AmountCents.Should().Be(7463);
        var attempt = _plan.Payments.Single(p => p.Status == PaymentStatus.Pending);
        attempt.Should().Match<Payment>(p => p.ListAmountCents == 9990 && p.ProrationCreditCents == 2527 && p.AmountCents == 7463);
    }

    [Fact]
    public async Task Proration_ChangeAsync_ShouldRecalculate_IgnoringAnEarlierPreview()
    {
        _plan.WithProfile("cus_1");
        OnPaidTeamWithOpeningPayment();
        var preview = await Sut.PreviewAsync(COMPANY, OWNER, "business", "monthly");
        preview.TotalAmountCents.Should().Be(7463);

        _plan.Now = START.AddDays(5); // 07/12: 16 dias usados, 14 restantes → floor(3990 × 14 ÷ 30) = 1862
        await Sut.ChangeAsync(COMPANY, OWNER, Change("business"));

        _plan.Charges.Single().AmountCents.Should().Be(9990 - 1862);
    }

    [Fact]
    public async Task Proration_CardApproved_ShouldKeepTheFullAmount_AndRestoreItAtTheProviderAfterCommit()
    {
        _plan.WithProfile("cus_1");
        OnPaidTeamWithOpeningPayment();

        await Sut.ChangeAsync(COMPANY, OWNER, CardChange("business"));

        _plan.Charges.Single().AmountCents.Should().Be(7463);
        var payment = _plan.Payments.Single(p => p.Kind == PaymentKind.Change);
        payment.Should().Match<Payment>(p => p.Status == PaymentStatus.Confirmed && p.ListAmountCents == 9990
            && p.ProrationCreditCents == 2527 && p.AmountCents == 7463);
        Subscription.FullAmountCents.Should().Be(9990);
        _plan.SubscriptionUpdates.Should().Contain(u => u.SubscriptionId == "sub_1" && u.Update.AmountCents == 9990
            && u.Update.UpdatePendingPayments == true);
    }

    [Fact]
    public async Task Proration_Blocked_ShouldGiveNoCredit()
    {
        _plan.WithProfile("cus_1");
        OnPaidTeamWithOpeningPayment();
        Subscription.BlockedAt = START;

        // Bloqueada só paga a renovação ou vai para o Grátis; a cotação (prévia) já sai sem crédito.
        var preview = await Sut.PreviewAsync(COMPANY, OWNER, "business", "monthly");

        preview.ProrationCreditCents.Should().Be(0);
        preview.TotalAmountCents.Should().Be(9990);
    }

    [Fact]
    public async Task Proration_WithoutAConfirmedPaymentOpeningThePeriod_ShouldGiveNoCredit()
    {
        _plan.WithProfile("cus_1");
        OnPaidTeam();

        await Sut.ChangeAsync(COMPANY, OWNER, Change("business"));

        _plan.Charges.Single().AmountCents.Should().Be(9990);
        _plan.Payments.Single().ProrationCreditCents.Should().Be(0);
    }

    // ---------- 008, US7 (T061): prévia ----------

    [Fact]
    public async Task Preview_Upgrade_ShouldShowCreditTotalAndNextFullCharge()
    {
        OnPaidTeamWithOpeningPayment();

        var preview = await Sut.PreviewAsync(COMPANY, OWNER, "business", "monthly");

        preview.Should().BeEquivalentTo(new PlanPreviewInfo
        {
            ChangeKind = "upgrade", ListAmountCents = 9990, ProrationCreditCents = 2527, ProrationDays = 19,
            TotalAmountCents = 7463, MinimumApplied = false, EffectiveAt = "on_payment", EffectiveDate = null,
            NextChargeAmountCents = 9990, NextChargeDate = new DateOnly(2027, 1, 2)
        });
        _plan.Charges.Should().BeEmpty();
        _plan.Payments.Should().ContainSingle("a prévia não grava nada");
    }

    [Fact]
    public async Task Preview_PeriodChange_ShouldBeImmediateWithCredit()
    {
        OnPaidTeamWithOpeningPayment();

        var preview = await Sut.PreviewAsync(COMPANY, OWNER, "team", "yearly");

        preview.ChangeKind.Should().Be("periodChange");
        preview.ListAmountCents.Should().Be(39900);
        preview.TotalAmountCents.Should().Be(39900 - 2527);
        preview.NextChargeDate.Should().Be(new DateOnly(2027, 12, 2));
    }

    [Fact]
    public async Task Preview_FromFree_ShouldBeAContractWithoutCredit()
    {
        var preview = await Sut.PreviewAsync(COMPANY, OWNER, "team", "monthly");

        preview.ChangeKind.Should().Be("contract");
        preview.ProrationCreditCents.Should().Be(0);
        preview.TotalAmountCents.Should().Be(3990);
    }

    [Fact]
    public async Task Preview_Downgrade_ShouldBeScheduledForTheEndOfThePeriod_WithoutChargeNow()
    {
        _plan.OnPlan(PlanCode.Business, BillingPeriod.Monthly, START);

        var preview = await Sut.PreviewAsync(COMPANY, OWNER, "team", "monthly");

        preview.ChangeKind.Should().Be("downgrade");
        preview.TotalAmountCents.Should().Be(0);
        preview.EffectiveAt.Should().Be("scheduled");
        preview.EffectiveDate.Should().Be(new DateOnly(2027, 1, 2));
        preview.NextChargeAmountCents.Should().Be(3990);
        preview.NextChargeDate.Should().Be(new DateOnly(2027, 1, 2));
    }

    [Fact]
    public async Task Preview_Free_ShouldBeScheduled()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START);

        var preview = await Sut.PreviewAsync(COMPANY, OWNER, "free", null);

        preview.ChangeKind.Should().Be("free");
        preview.EffectiveAt.Should().Be("scheduled");
        preview.EffectiveDate.Should().Be(new DateOnly(2027, 1, 2));
        preview.TotalAmountCents.Should().Be(0);
    }

    [Theory]
    [InlineData("team", "monthly")]   // igual à atual
    [InlineData("ouro", "monthly")]   // plano inválido
    [InlineData("business", "semanal")] // periodicidade inválida
    public async Task Preview_ShouldReturn400_ForInvalidOrSameCombination(string plan, string period)
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START);

        var act = () => Sut.PreviewAsync(COMPANY, OWNER, plan, period);

        await act.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task Preview_ShouldBeForbidden_ForNonOwners()
    {
        var act = () => Sut.PreviewAsync(COMPANY, EMPLOYEE, "team", "monthly");

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task PlanController_Preview_ShouldReturnTheQuote_InCamelCase()
    {
        var service = new Mock<ISubscriptionService>();
        service.Setup(s => s.PreviewAsync(COMPANY, OWNER, "business", "monthly")).ReturnsAsync(new PlanPreviewInfo
        {
            ChangeKind = "upgrade", ListAmountCents = 9990, ProrationCreditCents = 2527, TotalAmountCents = 7463
        });
        var controller = new PlanController(service.Object, new Mock<IPaymentEventService>().Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, OWNER.ToString()) }, "test"))
                }
            }
        };

        var result = await controller.Preview(COMPANY, "business", "monthly");

        var ok = result.Should().BeOfType<OkObjectResult>().Which;
        var json = JsonSerializer.Serialize(ok.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        json.Should().Contain("\"prorationCreditCents\":2527").And.Contain("\"changeKind\":\"upgrade\"");
    }
}
