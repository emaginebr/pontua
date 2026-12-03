using FluentAssertions;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Services;
using Pontua.Domain.Validators;
using Pontua.DTO.Billing;
using Pontua.DTO.Payments;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Domain;

/// <summary>Dados de cobrança e cobranças (005, US1 / T016).</summary>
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
        _plan.Profile.AsaasCustomerId.Should().BeNull("o cliente no Asaas nasce na 1ª cobrança");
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

        await Sut.SaveProfileAsync(COMPANY, OWNER, Info("529.982.247-25", email: "novo@padaria.com"));

        _plan.CustomerRequests.Should().ContainSingle(r => r.ExistingCustomerId == "cus_7" && r.CpfCnpj == PlanFixture.VALID_CPF
            && r.Email == "novo@padaria.com" && r.CompanyId == COMPANY);
        _plan.Profile!.AsaasCustomerId.Should().Be("cus_7");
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

        await act.Should().ThrowAsync<PaymentGatewayException>();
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
        _plan.Profile!.AsaasCustomerId.Should().Be("cus_1");
        _plan.Charges.Should().OnlyContain(c => c.CustomerId == "cus_1");
    }

    // ---------- Lista de cobranças (US4 / T040) ----------

    [Fact]
    public async Task ListPaymentsAsync_ShouldReturnMostRecentFirst_WithStatusAndInvoice()
    {
        var contract = _plan.AddPayment(status: PaymentStatus.Confirmed);
        _plan.Now = _plan.Now.AddMonths(1);
        var renewal = _plan.AddPayment(kind: PaymentKind.Renewal, status: PaymentStatus.Overdue);

        var list = await Sut.ListPaymentsAsync(COMPANY, OWNER);

        list.Select(p => (p.PaymentId, p.Kind, p.Status)).Should().Equal(
            (renewal.PaymentId, "renewal", "overdue"), (contract.PaymentId, "contract", "confirmed"));
        list[0].InvoiceUrl.Should().NotBeNull();
        list[0].AmountCents.Should().Be(3990);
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
        detail.Pix!.Payload.Should().Be("00020126-pix");
        detail.Boleto.Should().BeNull();
        _plan.RemoteQueries.Should().Be(0, "a última consulta foi há menos de 30 s");
    }

    [Fact]
    public async Task GetPaymentAsync_ShouldReturnBoletoInstructions()
    {
        _plan.AddPayment(method: PaymentMethod.Boleto, lastSyncedAt: _plan.Now);

        var detail = await Sut.GetPaymentAsync(COMPANY, OWNER, 1);

        detail.Boleto!.IdentificationField.Should().Be("23793.38128");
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
        card.InvoiceUrl.Should().NotBeNull();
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
}
