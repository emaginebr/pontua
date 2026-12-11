using FluentAssertions;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.DTO.Billing;
using Pontua.DTO.Plans;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Domain;

/// <summary>
/// T043 (008, US4; research R-06): o cliente no provedor nasce com as notificações do provedor desligadas
/// (<c>provider_notifications_disabled_at</c>); cliente antigo é desligado na próxima cobrança (e na diária — ver
/// <see cref="PaymentReconciliationRunnerTests"/>); documento recusado pelo provedor → 400 <c>payer_invalid</c> com
/// mensagem fixa, sem a descrição do provedor.
/// </summary>
public class ProviderCustomerTests
{
    private const long COMPANY = PlanFixture.COMPANY;
    private const long OWNER = PlanFixture.OWNER_USER;
    private static readonly DateTime START = PlanFixture.START;

    private readonly PlanFixture _plan = new PlanFixture().WithProvider();

    private static PlanChangeInsertInfo Pix() => new() { Plan = "team", BillingPeriod = "monthly", PaymentMethod = "pix" };

    [Fact]
    public async Task NewCustomer_ShouldBeMarkedWithNotificationsDisabled()
    {
        _plan.WithProfile();

        await _plan.Service.ChangeAsync(COMPANY, OWNER, Pix());

        _plan.Profile!.ProviderCustomerId.Should().Be("cus_1");
        _plan.Profile.ProviderNotificationsDisabledAt.Should().Be(START);
        _plan.NotificationsDisabled.Should().BeEmpty("a criação já vai com notificationDisabled");
    }

    [Fact]
    public async Task ExistingCustomerWithNotifications_ShouldBeDisabledOnTheNextCharge()
    {
        _plan.WithProfile("cus_legacy");

        await _plan.Service.ChangeAsync(COMPANY, OWNER, Pix());

        _plan.NotificationsDisabled.Should().Equal("cus_legacy");
        _plan.Profile!.ProviderNotificationsDisabledAt.Should().Be(START);
    }

    [Fact]
    public async Task DisablingFails_ShouldNotBlockTheCharge()
    {
        _plan.WithProfile("cus_legacy");
        _plan.DisableNotificationsFails = true;

        var result = await _plan.Service.ChangeAsync(COMPANY, OWNER, Pix());

        result.Result.Should().Be(PlanCodes.RESULT_PENDING);
        _plan.Profile!.ProviderNotificationsDisabledAt.Should().BeNull("a diária tenta de novo");
    }

    [Fact]
    public async Task AlreadyDisabled_ShouldNotCallTheProviderAgain()
    {
        _plan.WithProfile("cus_1").ProviderNotificationsDisabledAt = START.AddDays(-1);

        await _plan.Service.ChangeAsync(COMPANY, OWNER, Pix());

        _plan.NotificationsDisabled.Should().BeEmpty();
    }

    [Fact]
    public async Task DocumentRefusedByTheProvider_ShouldReturnPayerInvalid_WithTheFixedMessage()
    {
        _plan.WithProfile();
        _plan.CustomerFailure = new PaymentGatewayFailureException(PaymentGatewayFailureKind.Rejected,
            "O CPF/CNPJ informado é inválido (descrição do provedor).", "cpfCnpj");

        var act = () => _plan.Service.ChangeAsync(COMPANY, OWNER, Pix());

        var error = (await act.Should().ThrowAsync<PayerInvalidException>()).Which;
        error.Code.Should().Be("payer_invalid");
        error.Message.Should().Be(PayerInvalidException.DEFAULT_MESSAGE).And.NotContain("provedor");
        _plan.Payments.Should().BeEmpty();
        _plan.Subscription.Plan.Should().Be(PlanCode.Free);
    }

    [Fact]
    public async Task ProfileUpdate_RefusedByTheProvider_ShouldReturnPayerInvalid()
    {
        _plan.WithProfile("cus_1");
        _plan.CustomerFailure = new PaymentGatewayFailureException(PaymentGatewayFailureKind.Rejected, "texto do provedor", "email");

        var act = () => _plan.BillingService.SaveProfileAsync(COMPANY, OWNER,
            new BillingProfileInsertInfo { Name = "Padaria Sol Ltda", Email = "x@y.com" });

        (await act.Should().ThrowAsync<PayerInvalidException>()).Which.Message.Should().NotContain("texto do provedor");
    }

    [Fact]
    public async Task Simulated_ShouldNotMarkNotifications()
    {
        var plan = new PlanFixture();
        plan.WithProfile();

        await plan.Service.EnsureCustomerAsync(COMPANY);

        plan.Profile!.ProviderNotificationsDisabledAt.Should().BeNull();
        plan.NotificationsDisabled.Should().BeEmpty();
    }
}
