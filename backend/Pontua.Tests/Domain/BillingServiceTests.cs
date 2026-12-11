using FluentAssertions;
using Moq;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Services;
using Pontua.Domain.Validators;
using Pontua.DTO.Billing;
using Pontua.DTO.Payments;
using Pontua.DTO.Plans;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Domain;

/// <summary>Dados de cobrança e cobranças (005, US1 / T016; 008, US2 / T028: PDF do boleto, prazos e duplicidade).</summary>
public class BillingServiceTests
{
    private const long COMPANY = PlanFixture.COMPANY;
    private const long OWNER = PlanFixture.OWNER_USER;
    private const long EMPLOYEE = PlanFixture.EMPLOYEE_USER;

    private readonly PlanFixture _plan = new PlanFixture().WithProvider();
    private BillingService Sut => _plan.BillingService;

    private static BillingProfileInsertInfo Info(string? cpfCnpj = "12.345.678/0001-95", string name = "Padaria Sol Ltda",
        string email = "financeiro@padaria.com") => new() { Name = name, CpfCnpj = cpfCnpj, Email = email };

    // ---------- CPF/CNPJ ----------

    [Theory]
    [InlineData("529.982.247-25")]
    [InlineData("52998224725")]
    [InlineData("12.345.678/0001-95")]
    [InlineData("12345678000195")]
    [InlineData("11.222.333/0001-81")]
    public void IsValid_ShouldAcceptValidCpfAndCnpj_WithOrWithoutMask(string document) =>
        BillingDocuments.IsValid(document).Should().BeTrue();

    [Theory]
    [InlineData("529.982.247-26")]
    [InlineData("111.111.111-11")]
    [InlineData("12.345.678/0001-96")]
    [InlineData("00000000000000")]
    [InlineData("1234567890")]
    [InlineData("529982247250")]
    [InlineData("52998224725a")]
    [InlineData("")]
    public void IsValid_ShouldRefuseInvalidCheckDigitsOrLength(string document) =>
        BillingDocuments.IsValid(document).Should().BeFalse();

    [Theory]
    [InlineData("52998224725", "***.982.247-**")]
    [InlineData("12345678000195", "12.***.***/0001-**")]
    public void Mask_ShouldHideTheDocument(string digits, string expected) =>
        BillingDocuments.Mask(digits).Should().Be(expected);

    // ---------- Criação e atualização ----------

    [Fact]
    public async Task SaveProfileAsync_ShouldCreateWithDigitsOnly_AndReturnMasked()
    {
        var info = await Sut.SaveProfileAsync(COMPANY, OWNER, Info());

        _plan.Profile!.CpfCnpj.Should().Be("12345678000195");
        _plan.Profile.UpdatedByUserId.Should().Be(OWNER);
        _plan.Profile.ProviderCustomerId.Should().BeNull("o cliente no provedor nasce na 1ª cobrança");
        info.Should().BeEquivalentTo(new BillingProfileInfo
        {
            Name = "Padaria Sol Ltda", CpfCnpjMasked = "12.***.***/0001-**", PersonType = "company",
            Email = "financeiro@padaria.com", UpdatedAt = new DateOnly(2026, 12, 2)
        });
        _plan.CustomerRequests.Should().BeEmpty();
    }

    [Fact]
    public async Task SaveProfileAsync_ShouldReturnIndividual_ForCpf()
    {
        (await Sut.SaveProfileAsync(COMPANY, OWNER, Info("529.982.247-25"))).Should().Match<BillingProfileInfo>(p =>
            p.PersonType == "individual" && p.CpfCnpjMasked == "***.982.247-**");
    }

    [Theory]
    [InlineData("529.982.247-26")]
    [InlineData("12.345.678/0001-00")]
    [InlineData("123")]
    public async Task SaveProfileAsync_ShouldRefuseInvalidDocumentOnTheField_BeforeCallingTheProvider(string document)
    {
        var act = () => Sut.SaveProfileAsync(COMPANY, OWNER, Info(document));

        (await act.Should().ThrowAsync<ValidationException>()).Which.Errors
            .Should().ContainSingle(e => e.Field == "cpfCnpj" && e.Message == "CPF ou CNPJ inválido.");
        _plan.Profile.Should().BeNull();
        _plan.CustomerRequests.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SaveProfileAsync_ShouldRequireDocument_OnCreation(string? document)
    {
        var act = () => Sut.SaveProfileAsync(COMPANY, OWNER, Info(document));

        (await act.Should().ThrowAsync<ValidationException>()).Which.Errors
            .Should().ContainSingle(e => e.Field == "cpfCnpj" && e.Message == "Informe o CPF ou o CNPJ.");
        _plan.Profile.Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task SaveProfileAsync_ShouldKeepTheCurrentDocument_WhenUpdatingWithoutIt(string? document)
    {
        _plan.WithProfile();

        var info = await Sut.SaveProfileAsync(COMPANY, OWNER, Info(document, name: "Padaria Sol ME", email: "novo@padaria.com"));

        _plan.Profile!.CpfCnpj.Should().Be(PlanFixture.VALID_CNPJ);
        _plan.Profile.Name.Should().Be("Padaria Sol ME");
        _plan.Profile.Email.Should().Be("novo@padaria.com");
        info.CpfCnpjMasked.Should().Be("12.***.***/0001-**");
    }

    [Fact]
    public async Task SaveProfileAsync_ShouldReplaceTheDocument_WhenUpdatingWithANewOne()
    {
        _plan.WithProfile();

        await Sut.SaveProfileAsync(COMPANY, OWNER, Info("529.982.247-25"));

        _plan.Profile!.CpfCnpj.Should().Be(PlanFixture.VALID_CPF);
    }

    [Theory]
    [InlineData("A", "financeiro@padaria.com", "name")]
    [InlineData("Padaria", "sem-arroba", "email")]
    [InlineData("Padaria", "", "email")]
    public async Task SaveProfileAsync_ShouldValidateNameAndEmail(string name, string email, string field)
    {
        var act = () => Sut.SaveProfileAsync(COMPANY, OWNER, Info(name: name, email: email));

        (await act.Should().ThrowAsync<ValidationException>()).Which.Errors.Should().Contain(e => e.Field == field);
    }

    [Fact]
    public void Validator_ShouldAcceptMissingDocument_BecauseTheServiceDecides() =>
        new BillingProfileInsertInfoValidator().Validate(Info(null)).IsValid.Should().BeTrue();

    [Fact]
    public async Task SaveProfileAsync_ShouldPropagateToTheProvider_WhenTheCustomerAlreadyExists()
    {
        _plan.WithProfile("cus_7");

        // Mesmo documento (008, R-10: outro CPF/CNPJ = outro pagador, ver SavedCardServiceTests).
        await Sut.SaveProfileAsync(COMPANY, OWNER, Info("12.345.678/0001-95", email: "novo@padaria.com"));

        _plan.CustomerRequests.Should().ContainSingle(r => r.ExistingCustomerId == "cus_7" && r.CpfCnpj == PlanFixture.VALID_CNPJ
            && r.Email == "novo@padaria.com" && r.CompanyId == COMPANY);
        _plan.Profile!.ProviderCustomerId.Should().Be("cus_7");
    }

    [Fact]
    public async Task SaveProfileAsync_ShouldReturnTheProviderRejectionOnTheField_AndKeepTheProfile()
    {
        _plan.WithProfile("cus_7");
        _plan.CustomerFailure = new PaymentGatewayFailureException(PaymentGatewayFailureKind.Rejected, "O e-mail informado é inválido.", "email");

        var act = () => Sut.SaveProfileAsync(COMPANY, OWNER, Info(email: "x@y.com"));

        (await act.Should().ThrowAsync<ValidationException>()).Which.Errors.Should().ContainSingle(e => e.Field == "email");
        _plan.ProfileUpdates.Should().Be(0);
    }

    [Fact]
    public async Task SaveProfileAsync_ShouldReturn503_WhenTheProviderIsDown()
    {
        _plan.WithProfile("cus_7");
        _plan.CustomerFailure = new PaymentGatewayFailureException(PaymentGatewayFailureKind.Unavailable, "x");

        var act = () => Sut.SaveProfileAsync(COMPANY, OWNER, Info());

        await act.Should().ThrowAsync<PaymentUnavailableException>();
    }

    [Fact]
    public async Task ProfileEndpoints_ShouldBeOwnerOnly()
    {
        await FluentActions.Awaiting(() => Sut.SaveProfileAsync(COMPANY, EMPLOYEE, Info())).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => Sut.GetProfileAsync(COMPANY, EMPLOYEE)).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => Sut.GetPaymentAsync(COMPANY, EMPLOYEE, 1)).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => Sut.CancelPaymentAsync(COMPANY, EMPLOYEE, 1)).Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task GetProfileAsync_ShouldReturn404_WhenThereIsNoProfile()
    {
        await FluentActions.Awaiting(() => Sut.GetProfileAsync(COMPANY, OWNER)).Should().ThrowAsync<NotFoundException>();
    }

    // ---------- Cliente no provedor criado uma vez ----------

    [Fact]
    public async Task Contracting_ShouldCreateTheCustomerOnce_AndReuseIt()
    {
        _plan.WithProfile();

        await _plan.Service.ChangeAsync(COMPANY, OWNER, new() { Plan = "team", BillingPeriod = "monthly", PaymentMethod = "pix" });
        await _plan.Service.ChangeAsync(COMPANY, OWNER, new() { Plan = "business", BillingPeriod = "monthly", PaymentMethod = "pix" });

        _plan.CustomerRequests.Should().ContainSingle();
        _plan.Profile!.ProviderCustomerId.Should().Be("cus_1");
        _plan.Charges.Should().OnlyContain(c => c.CustomerId == "cus_1");
    }

    // ---------- Lista de cobranças (US4 / T040) ----------

    [Fact]
    public async Task ListPaymentsAsync_ShouldReturnMostRecentFirst_WithStatusAndWithoutProviderUrls()
    {
        var contract = _plan.AddPayment(status: PaymentStatus.Confirmed);
        _plan.Now = _plan.Now.AddMonths(1);
        var renewal = _plan.AddPayment(kind: PaymentKind.Renewal, status: PaymentStatus.Overdue);

        var list = await Sut.ListPaymentsAsync(COMPANY, OWNER);

        list.Select(p => (p.PaymentId, p.Kind, p.Status)).Should().Equal(
            (renewal.PaymentId, "renewal", "overdue"), (contract.PaymentId, "contract", "confirmed"));
        list[0].AmountCents.Should().Be(3990);
        list[0].ListAmountCents.Should().Be(3990, "cobrança anterior à 008: o cheio é o próprio valor cobrado");
        list[0].CanPay.Should().BeTrue("renovação vencida pode ser paga");
        list[1].CanCancel.Should().BeFalse();
        System.Text.Json.JsonSerializer.Serialize(list).Should().NotContain("invoice").And.NotContain("asaas")
            .And.NotContain("https://");
    }

    [Fact]
    public async Task ListPaymentsAsync_ShouldReturnAtMost50()
    {
        for (var i = 0; i < 55; i++)
        {
            _plan.AddPayment(status: PaymentStatus.Canceled);
            _plan.Now = _plan.Now.AddMinutes(1);
        }

        var list = await Sut.ListPaymentsAsync(COMPANY, OWNER);

        list.Should().HaveCount(50);
        list[0].PaymentId.Should().Be(55);
    }

    [Fact]
    public async Task ListPaymentsAsync_ShouldBeOwnerOnly()
    {
        await FluentActions.Awaiting(() => Sut.ListPaymentsAsync(COMPANY, EMPLOYEE)).Should().ThrowAsync<ForbiddenException>();
    }

    // ---------- Cobrança: detalhe e cancelamento ----------

    [Fact]
    public async Task GetPaymentAsync_ShouldReturnPixInstructions_ForAnOpenPixPayment()
    {
        _plan.AddPayment(lastSyncedAt: _plan.Now);

        var detail = await Sut.GetPaymentAsync(COMPANY, OWNER, 1);

        detail.Status.Should().Be("pending");
        detail.Kind.Should().Be("contract");
        detail.Method.Should().Be("pix");
        detail.Pix!.CopyPaste.Should().Be("00020126-pix");
        detail.Boleto.Should().BeNull();
        _plan.RemoteQueries.Should().Be(0, "a última consulta foi há menos de 30 s");
    }

    [Fact]
    public async Task GetPaymentAsync_ShouldReturnBoletoInstructions()
    {
        _plan.AddPayment(method: PaymentMethod.Boleto, lastSyncedAt: _plan.Now);

        var detail = await Sut.GetPaymentAsync(COMPANY, OWNER, 1);

        detail.Boleto!.DigitableLine.Should().Be("23793.38128");
        detail.Boleto.PdfUrl.Should().Be($"/api/companies/{COMPANY}/payments/1/boleto.pdf", "o PDF sai pela própria API");
        detail.Pix.Should().BeNull();
    }

    [Fact]
    public async Task GetPaymentAsync_ShouldNotReturnInstructions_ForCardOrClosedPayments()
    {
        _plan.AddPayment(method: PaymentMethod.CreditCard, lastSyncedAt: _plan.Now);
        _plan.AddPayment(status: PaymentStatus.Canceled);

        var card = await Sut.GetPaymentAsync(COMPANY, OWNER, 1);
        var canceled = await Sut.GetPaymentAsync(COMPANY, OWNER, 2);

        card.Pix.Should().BeNull();
        card.Boleto.Should().BeNull();
        canceled.Pix.Should().BeNull();
    }

    [Fact]
    public async Task GetPaymentAsync_ShouldReconcileAndActivate_WhenTheProviderConfirmed()
    {
        _plan.WithProfile("cus_1");
        _plan.AddPayment(lastSyncedAt: _plan.Now.AddSeconds(-31));
        _plan.RemoteStatus = GatewayCodes.STATUS_CONFIRMED;

        var detail = await Sut.GetPaymentAsync(COMPANY, OWNER, 1);

        detail.Status.Should().Be("confirmed");
        detail.Pix.Should().BeNull();
        _plan.Subscription.Plan.Should().Be(PlanCode.Team);
    }

    [Fact]
    public async Task GetPaymentAsync_ShouldReturn404_ForAnotherCompanysPayment()
    {
        _plan.AddPayment().CompanyId = 99;

        await FluentActions.Awaiting(() => Sut.GetPaymentAsync(COMPANY, OWNER, 1)).Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task CancelPaymentAsync_ShouldCancelThePendingAttempt_AndItsSubscription_Idempotently()
    {
        var payment = _plan.AddPayment();

        await Sut.CancelPaymentAsync(COMPANY, OWNER, 1);
        await Sut.CancelPaymentAsync(COMPANY, OWNER, 1);

        payment.Status.Should().Be(PaymentStatus.Canceled);
        payment.FailureReason.Should().Be("Cancelada pelo responsável.");
        _plan.CanceledSubscriptions.Should().Equal("sub_old1");
        _plan.Subscription.Plan.Should().Be(PlanCode.Free);
    }

    [Theory]
    [InlineData(PaymentKind.Renewal, PaymentStatus.Pending)]
    [InlineData(PaymentKind.Contract, PaymentStatus.Confirmed)]
    public async Task CancelPaymentAsync_ShouldRefuseRenewalsAndPaidPayments(PaymentKind kind, PaymentStatus status)
    {
        _plan.AddPayment(kind: kind, status: status);

        await FluentActions.Awaiting(() => Sut.CancelPaymentAsync(COMPANY, OWNER, 1)).Should().ThrowAsync<BusinessRuleException>();
        _plan.CanceledSubscriptions.Should().BeEmpty();
    }

    // ---------- 008, US2 (T028): PIX/boleto no próprio Pontua ----------

    [Fact]
    public async Task GetBoletoPdfAsync_ShouldReturnThePdf_ForAnOpenBoleto()
    {
        _plan.AddPayment(method: PaymentMethod.Boleto);

        var pdf = await Sut.GetBoletoPdfAsync(COMPANY, OWNER, 1);

        pdf.Should().Equal(_plan.BankSlipPdf);
    }

    [Theory]
    [InlineData(PaymentMethod.Pix, PaymentStatus.Pending)]
    [InlineData(PaymentMethod.CreditCard, PaymentStatus.Pending)]
    [InlineData(PaymentMethod.Boleto, PaymentStatus.Confirmed)]
    [InlineData(PaymentMethod.Boleto, PaymentStatus.Canceled)]
    public async Task GetBoletoPdfAsync_ShouldReturn404_WhenItIsNotAnOpenBoleto(PaymentMethod method, PaymentStatus status)
    {
        _plan.AddPayment(method: method, status: status);

        var act = () => Sut.GetBoletoPdfAsync(COMPANY, OWNER, 1);

        (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(BillingService.BOLETO_NOT_FOUND_MESSAGE);
    }

    [Fact]
    public async Task GetBoletoPdfAsync_ShouldReturn404_ForAnotherCompanysPaymentOrMissingPdf()
    {
        var other = _plan.AddPayment(method: PaymentMethod.Boleto);
        other.CompanyId = 99;
        _plan.AddPayment(method: PaymentMethod.Boleto);
        _plan.BankSlipPdf = null;

        await FluentActions.Awaiting(() => Sut.GetBoletoPdfAsync(COMPANY, OWNER, 1)).Should().ThrowAsync<NotFoundException>();
        await FluentActions.Awaiting(() => Sut.GetBoletoPdfAsync(COMPANY, OWNER, 2)).Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task GetBoletoPdfAsync_ShouldBeOwnerOnly()
    {
        _plan.AddPayment(method: PaymentMethod.Boleto);

        await FluentActions.Awaiting(() => Sut.GetBoletoPdfAsync(COMPANY, EMPLOYEE, 1)).Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task GetBoletoPdfAsync_ShouldReturn503_WhenTheProviderIsDown()
    {
        _plan.AddPayment(method: PaymentMethod.Boleto);
        _plan.Gateway.Setup(g => g.GetBankSlipPdfAsync(It.IsAny<string>()))
            .ThrowsAsync(new PaymentGatewayFailureException(PaymentGatewayFailureKind.Unavailable, "fora"));

        await FluentActions.Awaiting(() => Sut.GetBoletoPdfAsync(COMPANY, OWNER, 1)).Should().ThrowAsync<PaymentUnavailableException>();
    }

    [Fact]
    public async Task GetPaymentAsync_PixWithoutProviderExpiration_ShouldExpireIn24Hours_InBrasilia()
    {
        // Criada 2026-12-02 15:00 UTC (12:00 em Brasília) → válida até 2026-12-03 12:00 em Brasília.
        _plan.AddPayment(lastSyncedAt: _plan.Now);

        var detail = await Sut.GetPaymentAsync(COMPANY, OWNER, 1);

        detail.Pix!.ExpiresAt.Should().Be(new DateTime(2026, 12, 3, 12, 0, 0));
    }

    [Fact]
    public async Task Contracting_ShouldDuePixToday_AndBoletoIn3Days_InBrasilia()
    {
        // 2026-12-03 02:00 UTC ainda é 2026-12-02 (23:00) em Brasília.
        _plan.WithProfile("cus_1");
        _plan.Now = new DateTime(2026, 12, 3, 2, 0, 0, DateTimeKind.Utc);

        await _plan.Service.ChangeAsync(COMPANY, OWNER, new PlanChangeInsertInfo
        {
            Plan = "team", BillingPeriod = "monthly", Payment = new PaymentInsertInfo { Method = "boleto" }
        });
        await _plan.Service.ChangeAsync(COMPANY, OWNER, new PlanChangeInsertInfo
        {
            Plan = "team", BillingPeriod = "yearly", Payment = new PaymentInsertInfo { Method = "pix" }
        });

        _plan.Charges.Select(c => c.NextDueDate).Should().Equal(new DateOnly(2026, 12, 5), new DateOnly(2026, 12, 2));
    }

    [Fact]
    public async Task Contracting_WithTheSamePendingAttempt_ShouldReturn409WithIt_WithoutANewCharge()
    {
        _plan.WithProfile("cus_1");
        var pending = _plan.AddPayment(plan: PlanCode.Team, period: BillingPeriod.Monthly, method: PaymentMethod.Pix);

        var act = () => _plan.Service.ChangeAsync(COMPANY, OWNER, new PlanChangeInsertInfo
        {
            Plan = "team", BillingPeriod = "monthly", Payment = new PaymentInsertInfo { Method = "pix" }
        });

        var error = (await act.Should().ThrowAsync<PaymentPendingException>()).Which;
        error.Code.Should().Be("payment_pending");
        error.Payment!.PaymentId.Should().Be(pending.PaymentId);
        error.Payment.Pix!.CopyPaste.Should().Be("00020126-pix");
        _plan.Charges.Should().BeEmpty();
        pending.Status.Should().Be(PaymentStatus.Pending);
    }

    [Theory]
    [InlineData("team", "yearly", "pix")]
    [InlineData("team", "monthly", "boleto")]
    [InlineData("business", "monthly", "pix")]
    public async Task Contracting_WithADifferentAttempt_ShouldCancelThePreviousOne(string plan, string period, string method)
    {
        _plan.WithProfile("cus_1");
        var previous = _plan.AddPayment(plan: PlanCode.Team, period: BillingPeriod.Monthly, method: PaymentMethod.Pix);

        var result = await _plan.Service.ChangeAsync(COMPANY, OWNER, new PlanChangeInsertInfo
        {
            Plan = plan, BillingPeriod = period, Payment = new PaymentInsertInfo { Method = method }
        });

        result.Result.Should().Be("pending");
        previous.Status.Should().Be(PaymentStatus.Canceled);
        previous.FailureReason.Should().Be(SubscriptionService.REPLACED_REASON);
        _plan.CanceledSubscriptions.Should().Equal("sub_old1");
        _plan.Payments.Count(p => p.IsChangeAttempt && p.Status == PaymentStatus.Pending).Should().Be(1);
    }

    [Fact]
    public async Task Contracting_ShouldReturnTheInstructionsReady()
    {
        _plan.WithProfile("cus_1");

        var result = await _plan.Service.ChangeAsync(COMPANY, OWNER, new PlanChangeInsertInfo
        {
            Plan = "team", BillingPeriod = "monthly", Payment = new PaymentInsertInfo { Method = "boleto" }
        });

        result.Payment!.Boleto!.DigitableLine.Should().Be("23793.38128");
        result.Payment.Boleto.PdfUrl.Should().Be($"/api/companies/{COMPANY}/payments/1/boleto.pdf");
    }
}
