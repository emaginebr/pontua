using FluentAssertions;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.DTO.Billing;
using Pontua.DTO.Payments;
using Pontua.DTO.Plans;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Domain;

/// <summary>
/// T052 (008, US6; research R-10): cartão salvo por empresa. Salva só quando a cobrança é aceita (aprovada ou em análise),
/// tokenização com falha não bloqueia a compra, sem chave de cifragem o recurso fica desligado, uso com cliente divergente
/// ou token ilegível apaga e devolve <c>saved_card_unavailable</c>, recusa com o salvo mantém o cartão, a cobrança que
/// salvou e terminou sem pagamento apaga só se ainda for o mesmo, troca do CPF/CNPJ apaga e remover não mexe na assinatura.
/// </summary>
public class SavedCardServiceTests
{
    private const long COMPANY = PlanFixture.COMPANY;
    private const long OWNER = PlanFixture.OWNER_USER;
    private const long EMPLOYEE = PlanFixture.EMPLOYEE_USER;
    private static readonly DateTime START = PlanFixture.START;

    private readonly PlanFixture _plan = new PlanFixture(savedCardEnabled: true).WithProvider();
    private SubscriptionService Sut => _plan.Service;
    private CompanySubscription Subscription => _plan.Subscription;

    public SavedCardServiceTests()
    {
        _plan.WithProfile("cus_1");
    }

    private static PlanChangeInsertInfo SaveCardChange(string plan = "business")
    {
        var card = PlanFixture.Card();
        card.SaveCard = true;
        return new PlanChangeInsertInfo { Plan = plan, BillingPeriod = "monthly", Payment = card };
    }

    private static PlanChangeInsertInfo SavedCardChange(string plan = "business") => new()
    {
        Plan = plan, BillingPeriod = "monthly",
        Payment = new PaymentInsertInfo { Method = PaymentInsertInfo.METHOD_CREDIT_CARD, UseSavedCard = true }
    };

    private string Decrypt(CompanySavedCard card)
    {
        _plan.Protector!.TryUnprotect(card.TokenEncrypted, out var token).Should().BeTrue();
        return token;
    }

    // ---------- Salvar ----------

    [Fact]
    public async Task SaveCard_Approved_ShouldTokenizeBeforeCharging_ChargeWithTheToken_AndSaveEncrypted()
    {
        var result = await Sut.ChangeAsync(COMPANY, OWNER, SaveCardChange());

        result.Result.Should().Be(PlanCodes.RESULT_APPLIED);
        result.CardSaved.Should().BeTrue();
        result.CardSavedMessage.Should().Be("Cartão salvo para as próximas compras.");
        _plan.Tokenizations.Should().ContainSingle(t => t.CustomerId == "cus_1" && t.RemoteIp == PlanFixture.CLIENT_IP);
        var charged = _plan.Charges.Single().Card!;
        charged.Token.Should().Be("tok_test_1");
        charged.CreditCard.Should().BeNull("com o token, o cartão digitado não segue para a cobrança");

        var payment = _plan.Payments.Single();
        var saved = _plan.SavedCard!;
        saved.Should().Match<CompanySavedCard>(c => c.CompanyId == COMPANY && c.ProviderCustomerId == "cus_1" && c.Brand == "VISA"
            && c.Last4 == "4242" && c.SavedByUserId == OWNER && c.SourcePaymentId == payment.PaymentId);
        saved.TokenEncrypted.Should().NotContain("tok_test_1");
        Decrypt(saved).Should().Be("tok_test_1");
        payment.SavedCardOnPayment.Should().BeTrue();
        payment.PaidWithSavedCard.Should().BeFalse();
    }

    [Fact]
    public async Task SaveCard_InAnalysis_ShouldAlsoSave()
    {
        _plan.CardOutcome = GatewayCardOutcome.Pending;

        var result = await Sut.ChangeAsync(COMPANY, OWNER, SaveCardChange());

        result.Result.Should().Be(PlanCodes.RESULT_PENDING);
        result.CardSaved.Should().BeTrue();
        _plan.SavedCard.Should().NotBeNull();
    }

    [Fact]
    public async Task SaveCard_RefusedRightAway_ShouldNotSave()
    {
        _plan.CardOutcome = GatewayCardOutcome.Refused;

        var act = () => Sut.ChangeAsync(COMPANY, OWNER, SaveCardChange());

        (await act.Should().ThrowAsync<PaymentRefusedException>()).Which.Message.Should().Be(PaymentRefusedException.CARD_MESSAGE);
        _plan.SavedCard.Should().BeNull();
    }

    [Fact]
    public async Task SaveCard_TokenizationFails_ShouldBuyWithTheTypedCard_AndReturnCardSavedFalse()
    {
        _plan.TokenizeFails = true;

        var result = await Sut.ChangeAsync(COMPANY, OWNER, SaveCardChange());

        result.Result.Should().Be(PlanCodes.RESULT_APPLIED);
        result.CardSaved.Should().BeFalse();
        result.CardSavedMessage.Should().Be("Não foi possível salvar o cartão. A compra foi concluída normalmente.");
        _plan.Charges.Single().Card!.CreditCard!.Number.Should().Be("4111111111111111");
        _plan.SavedCard.Should().BeNull();
    }

    [Fact]
    public async Task SaveCard_RecordingFails_ShouldKeepThePurchase_AndReturnCardSavedFalse()
    {
        _plan.SaveCardFails = true;

        var result = await Sut.ChangeAsync(COMPANY, OWNER, SaveCardChange());

        result.Result.Should().Be(PlanCodes.RESULT_APPLIED);
        result.CardSaved.Should().BeFalse();
        Subscription.Plan.Should().Be(PlanCode.Business);
    }

    [Fact]
    public async Task SaveCard_WithoutEncryptionKey_ShouldBeIgnored()
    {
        var plan = new PlanFixture().WithProvider();
        plan.WithProfile("cus_1");

        var result = await plan.Service.ChangeAsync(COMPANY, OWNER, SaveCardChange());

        result.Result.Should().Be(PlanCodes.RESULT_APPLIED);
        result.CardSaved.Should().BeNull();
        result.CardSavedMessage.Should().BeNull();
        plan.Tokenizations.Should().BeEmpty();
        plan.SavedCard.Should().BeNull();
        result.Overview!.Payments.SavedCardEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task SaveCard_ShouldReplaceThePreviousCard()
    {
        _plan.WithSavedCard(token: "tok_old", sourcePaymentId: 99);

        await Sut.ChangeAsync(COMPANY, OWNER, SaveCardChange());

        Decrypt(_plan.SavedCard!).Should().Be("tok_test_1");
        _plan.SavedCard!.SourcePaymentId.Should().Be(_plan.Payments.Single().PaymentId);
    }

    // ---------- Usar ----------

    [Fact]
    public async Task UseSavedCard_ShouldChargeWithTheDecryptedToken()
    {
        _plan.WithSavedCard();

        var result = await Sut.ChangeAsync(COMPANY, OWNER, SavedCardChange());

        result.Result.Should().Be(PlanCodes.RESULT_APPLIED);
        result.CardSaved.Should().BeNull();
        var charged = _plan.Charges.Single().Card!;
        charged.Token.Should().Be("tok_saved");
        charged.RemoteIp.Should().Be(PlanFixture.CLIENT_IP);
        _plan.Payments.Single().PaidWithSavedCard.Should().BeTrue();
        _plan.Tokenizations.Should().BeEmpty();
    }

    [Fact]
    public async Task UseSavedCard_WithoutACard_ShouldReturnSavedCardUnavailable()
    {
        var act = () => Sut.ChangeAsync(COMPANY, OWNER, SavedCardChange());

        var error = (await act.Should().ThrowAsync<SavedCardUnavailableException>()).Which;
        error.Code.Should().Be("saved_card_unavailable");
        error.Message.Should().Be("Não há cartão salvo. Use outro cartão.");
        _plan.Charges.Should().BeEmpty();
    }

    [Fact]
    public async Task UseSavedCard_FromAnotherCustomer_ShouldDeleteIt_AndReturnOtherPayer()
    {
        _plan.WithSavedCard(customerId: "cus_old");

        var act = () => Sut.ChangeAsync(COMPANY, OWNER, SavedCardChange());

        (await act.Should().ThrowAsync<SavedCardUnavailableException>()).Which.Message
            .Should().Be("O cartão salvo não vale mais para estes dados de cobrança. Use outro cartão.");
        _plan.SavedCard.Should().BeNull();
        _plan.Charges.Should().BeEmpty();
        _plan.Payments.Should().BeEmpty();
    }

    [Fact]
    public async Task UseSavedCard_Unreadable_ShouldDeleteIt_AndReturnSavedCardUnavailable()
    {
        _plan.WithSavedCard().TokenEncrypted = Convert.ToBase64String(new byte[40]);

        var act = () => Sut.ChangeAsync(COMPANY, OWNER, SavedCardChange());

        await act.Should().ThrowAsync<SavedCardUnavailableException>();
        _plan.SavedCard.Should().BeNull();
        _plan.Charges.Should().BeEmpty();
    }

    [Fact]
    public async Task UseSavedCard_Refused_ShouldKeepTheCard_AndSayItWasTheSavedOne()
    {
        _plan.WithSavedCard();
        _plan.CardOutcome = GatewayCardOutcome.Refused;

        var act = () => Sut.ChangeAsync(COMPANY, OWNER, SavedCardChange());

        var error = (await act.Should().ThrowAsync<PaymentRefusedException>()).Which;
        error.Message.Should().Be("O cartão salvo foi recusado. Use outro cartão.");
        error.SavedCard.Should().BeTrue();
        _plan.SavedCard.Should().NotBeNull();
    }

    [Fact]
    public async Task PayAsync_WithTheSavedCard_ShouldPayTheRenewalWithTheToken()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START.AddMonths(-1));
        Subscription.ProviderSubscriptionId = "sub_cur";
        var renewal = _plan.AddPayment(kind: PaymentKind.Renewal);
        renewal.ProviderSubscriptionId = "sub_cur";
        renewal.PeriodStart = Subscription.CurrentPeriodEnd;
        renewal.PeriodEnd = Subscription.CurrentPeriodEnd!.Value.AddMonths(1);
        _plan.WithSavedCard();

        await _plan.BillingService.PayAsync(COMPANY, OWNER, renewal.PaymentId,
            new PaymentInsertInfo { Method = PaymentInsertInfo.METHOD_CREDIT_CARD, UseSavedCard = true });

        _plan.CardPayments.Should().ContainSingle(c => c.PaymentId == renewal.ProviderPaymentId && c.Card.Token == "tok_saved");
        renewal.PaidWithSavedCard.Should().BeTrue();
    }

    [Fact]
    public async Task ChangePaymentMethod_WithSaveCard_ShouldUpdateTheRenewalsWithTheToken_AndSave()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START);
        Subscription.ProviderSubscriptionId = "sub_cur";
        var card = PlanFixture.Card();
        var info = new PaymentMethodInsertInfo
        {
            Method = card.Method, CreditCard = card.CreditCard, CreditCardHolder = card.CreditCardHolder, SaveCard = true
        };

        await Sut.ChangePaymentMethodAsync(COMPANY, OWNER, info);

        _plan.CardUpdates.Should().ContainSingle(u => u.SubscriptionId == "sub_cur" && u.Card.Token == "tok_test_1");
        _plan.SavedCard.Should().NotBeNull();
        _plan.SavedCard!.SourcePaymentId.Should().BeNull();
        Subscription.PaymentMethod.Should().Be(PaymentMethod.CreditCard);
    }

    // ---------- Apagar ----------

    [Fact]
    public async Task ThePaymentThatSavedTheCard_EndingUnpaid_ShouldDeleteIt()
    {
        _plan.CardOutcome = GatewayCardOutcome.Pending;
        await Sut.ChangeAsync(COMPANY, OWNER, SaveCardChange());
        var attempt = _plan.Payments.Single();
        _plan.SavedCard.Should().NotBeNull();

        await _plan.ApplyRemoteAsync(attempt.ProviderPaymentId!, GatewayCodes.STATUS_DECLINED);

        attempt.Status.Should().Be(PaymentStatus.Declined);
        _plan.SavedCard.Should().BeNull();
    }

    [Fact]
    public async Task ThePaymentThatSavedTheCard_EndingUnpaid_ShouldKeepACardSavedLaterByAnotherPurchase()
    {
        _plan.CardOutcome = GatewayCardOutcome.Pending;
        await Sut.ChangeAsync(COMPANY, OWNER, SaveCardChange());
        var attempt = _plan.Payments.Single();
        _plan.WithSavedCard(token: "tok_newer", sourcePaymentId: 99);

        await _plan.ApplyRemoteAsync(attempt.ProviderPaymentId!, GatewayCodes.STATUS_OVERDUE);

        attempt.Status.Should().Be(PaymentStatus.Canceled);
        _plan.SavedCard.Should().NotBeNull();
        Decrypt(_plan.SavedCard!).Should().Be("tok_newer");
    }

    [Fact]
    public async Task CancelingThePendingAttemptThatSavedTheCard_ShouldDeleteIt()
    {
        _plan.CardOutcome = GatewayCardOutcome.Pending;
        await Sut.ChangeAsync(COMPANY, OWNER, SaveCardChange());
        var attempt = _plan.Payments.Single();

        await _plan.BillingService.CancelPaymentAsync(COMPANY, OWNER, attempt.PaymentId);

        _plan.SavedCard.Should().BeNull();
    }

    [Fact]
    public async Task ChangingTheDocument_ShouldDeleteTheCard_AndForgetTheCustomer()
    {
        _plan.WithSavedCard();
        _plan.Profile!.ProviderNotificationsDisabledAt = START;

        var info = await _plan.BillingService.SaveProfileAsync(COMPANY, OWNER, new BillingProfileInsertInfo
        {
            Name = "Ana Silva", CpfCnpj = "529.982.247-25", Email = "ana@padaria.com"
        });

        info.SavedCardRemoved.Should().BeTrue();
        _plan.SavedCard.Should().BeNull();
        _plan.Profile!.ProviderCustomerId.Should().BeNull();
        _plan.Profile.ProviderNotificationsDisabledAt.Should().BeNull();
        _plan.CustomerRequests.Should().BeEmpty("o cliente novo nasce na próxima cobrança");
    }

    [Fact]
    public async Task KeepingTheDocument_ShouldKeepTheCard()
    {
        _plan.WithSavedCard();

        var info = await _plan.BillingService.SaveProfileAsync(COMPANY, OWNER, new BillingProfileInsertInfo
        {
            Name = "Padaria Sol Ltda", CpfCnpj = "12.345.678/0001-95", Email = "outro@padaria.com"
        });

        info.SavedCardRemoved.Should().BeFalse();
        _plan.SavedCard.Should().NotBeNull();
        _plan.Profile!.ProviderCustomerId.Should().Be("cus_1");
    }

    [Fact]
    public async Task Remove_ShouldDeleteOnlyTheCard_AndBeIdempotent()
    {
        _plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, START);
        Subscription.ProviderSubscriptionId = "sub_cur";
        Subscription.PaymentMethod = PaymentMethod.CreditCard;
        Subscription.CardLast4 = "4242";
        _plan.WithSavedCard();

        await _plan.SavedCards.RemoveAsync(COMPANY, OWNER);
        await _plan.SavedCards.RemoveAsync(COMPANY, OWNER);

        _plan.SavedCard.Should().BeNull();
        Subscription.PaymentMethod.Should().Be(PaymentMethod.CreditCard);
        Subscription.CardLast4.Should().Be("4242");
        _plan.SubscriptionUpdates.Should().BeEmpty();
        _plan.CardUpdates.Should().BeEmpty();
    }

    [Fact]
    public async Task GetAndRemove_ShouldBeOnlyForTheOwner()
    {
        _plan.WithSavedCard();

        var get = () => _plan.SavedCards.GetAsync(COMPANY, EMPLOYEE);
        var remove = () => _plan.SavedCards.RemoveAsync(COMPANY, EMPLOYEE);

        await get.Should().ThrowAsync<ForbiddenException>();
        await remove.Should().ThrowAsync<ForbiddenException>();
        _plan.SavedCard.Should().NotBeNull();
    }

    [Fact]
    public async Task Get_ShouldReturnOnlyBrandLast4AndDate_OrNullWithoutCard()
    {
        (await _plan.SavedCards.GetAsync(COMPANY, OWNER)).Should().BeNull();
        _plan.WithSavedCard();

        var info = await _plan.SavedCards.GetAsync(COMPANY, OWNER);

        info.Should().BeEquivalentTo(new SavedCardInfo { Brand = "VISA", Last4 = "4242", SavedAt = new DateOnly(2026, 12, 2) });
    }

    [Fact]
    public async Task Overview_ShouldShowTheSavedCard_ToTheOwnerOnly_AndEnableTheFeature()
    {
        _plan.WithSavedCard();

        var owner = await Sut.GetOverviewAsync(COMPANY, OWNER);

        owner.Payments.SavedCardEnabled.Should().BeTrue();
        owner.SavedCard!.Last4.Should().Be("4242");
    }
}
