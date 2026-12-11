using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Pontua.API.Extensions;
using Pontua.Application.Json;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Models;
using Pontua.DTO.Billing;
using Pontua.DTO.Payments;
using Pontua.DTO.Plans;
using Pontua.DTO.Settings;
using Pontua.Infra.AppServices;
using Pontua.Tests.Domain.Support;
using Pontua.Tests.Infra;

namespace Pontua.Tests.API;

/// <summary>
/// T041 (008, US4; FR-017/SC-004): nada do que a API devolve ou o Pontua envia por e-mail cita a instituição de pagamento
/// nem expõe ids dela. Respostas reais (geradas pelos serviços com a porta mockada, ids no formato da instituição:
/// <c>pay_</c>, <c>cus_</c>, <c>sub_</c>, <c>evt_</c>) serializadas com o JSON da API, envelopes de erro de pagamento e
/// todos os templates de e-mail renderizados.
/// </summary>
public class PaymentNeutralityTests
{
    private static readonly string[] FORBIDDEN = { "asaas", "pay_", "cus_", "sub_", "evt_", "tok_", "sim-" };

    private static readonly JsonSerializerOptions JSON = new JsonSerializerOptions(JsonSerializerDefaults.Web).ConfigurePontuaJson();

    private const long COMPANY = PlanFixture.COMPANY;
    private const long OWNER = PlanFixture.OWNER_USER;

    private static void ShouldBeNeutral(string label, string text)
    {
        foreach (var term in FORBIDDEN)
            text.Should().NotContainEquivalentOf(term, $"{label} não pode citar a instituição nem ids dela");
    }

    private static void ShouldSerializeNeutral(string label, object? value) =>
        ShouldBeNeutral(label, JsonSerializer.Serialize(value, value?.GetType() ?? typeof(object), JSON));

    /// <summary>Empresa no Equipe mensal com cobrança de abertura, cliente e assinatura na instituição.</summary>
    private static PlanFixture PaidCompany()
    {
        var plan = new PlanFixture(savedCardEnabled: true).WithProvider();
        plan.WithProfile("cus_1");
        plan.OnPlan(PlanCode.Team, BillingPeriod.Monthly, PlanFixture.START.AddDays(-10));
        plan.Subscription.ProviderSubscriptionId = "sub_prev";
        plan.Subscription.PaymentMethod = PaymentMethod.Pix;
        var opening = plan.AddPayment(status: PaymentStatus.Confirmed);
        opening.PeriodStart = plan.Subscription.CurrentPeriodStart;
        opening.PeriodEnd = plan.Subscription.CurrentPeriodEnd;
        return plan;
    }

    [Fact]
    public async Task Responses_ShouldBeNeutral()
    {
        var plan = PaidCompany();
        var card = PlanFixture.Card();
        card.SaveCard = true;

        var checkout = await plan.Service.ChangeAsync(COMPANY, OWNER,
            new PlanChangeInsertInfo { Plan = "business", BillingPeriod = "monthly", Payment = card });
        var renewal = plan.AddPayment(kind: PaymentKind.Renewal, plan: PlanCode.Business);
        renewal.ProviderSubscriptionId = "sub_1";
        renewal.LastSyncedAt = plan.Now;
        var detail = await plan.BillingService.GetPaymentAsync(COMPANY, OWNER, renewal.PaymentId);
        var list = await plan.BillingService.ListPaymentsAsync(COMPANY, OWNER);
        var overview = await plan.Service.GetOverviewAsync(COMPANY, OWNER);
        var summary = await plan.Service.GetSummaryAsync(COMPANY);
        var preview = await plan.Service.PreviewAsync(COMPANY, OWNER, "unlimited", "yearly");
        var savedCard = await plan.SavedCards.GetAsync(COMPANY, OWNER);
        var profile = await plan.BillingService.GetProfileAsync(COMPANY, OWNER);

        checkout.CardSaved.Should().BeTrue("o cenário cobre a resposta com o cartão salvo");
        savedCard.Should().NotBeNull();
        detail.Pix.Should().NotBeNull("o cenário cobre a resposta com as instruções do PIX");
        ShouldSerializeNeutral(nameof(PaymentCheckoutResult), checkout);
        ShouldSerializeNeutral(nameof(PaymentDetailInfo), detail);
        ShouldSerializeNeutral("List<PaymentInfo>", list);
        ShouldSerializeNeutral(nameof(PlanOverview), overview);
        ShouldSerializeNeutral("summary", summary);
        ShouldSerializeNeutral(nameof(PlanPreviewInfo), preview);
        ShouldSerializeNeutral(nameof(SavedCardInfo), savedCard);
        ShouldSerializeNeutral(nameof(BillingProfileInfo), profile);
    }

    [Fact]
    public async Task ErrorEnvelopes_ShouldBeNeutral()
    {
        var plan = PaidCompany();
        plan.CardOutcome = GatewayCardOutcome.Refused;
        var refused = await FluentActions.Awaiting(() => plan.Service.ChangeAsync(COMPANY, OWNER,
                new PlanChangeInsertInfo { Plan = "business", BillingPeriod = "monthly", Payment = PlanFixture.Card() }))
            .Should().ThrowAsync<PaymentRefusedException>();

        var pendingPlan = PaidCompany();
        await pendingPlan.Service.ChangeAsync(COMPANY, OWNER, new PlanChangeInsertInfo { Plan = "business", BillingPeriod = "monthly", PaymentMethod = "pix" });
        var pending = await FluentActions.Awaiting(() => pendingPlan.Service.ChangeAsync(COMPANY, OWNER,
                new PlanChangeInsertInfo { Plan = "business", BillingPeriod = "monthly", PaymentMethod = "pix" }))
            .Should().ThrowAsync<PaymentPendingException>();

        var errors = new DomainException[]
        {
            refused.Which, pending.Which, new PaymentUnavailableException(), new CardInvalidException(),
            new PayerInvalidException("cpfCnpj"), new SavedCardUnavailableException(), new SavedCardUnavailableException(otherPayer: true),
            new PaymentNotPayableException(), new BillingProfileRequiredException()
        };

        foreach (var error in errors)
            ShouldSerializeNeutral(error.GetType().Name, ControllerErrorExtensions.ToErrorResult(error));
        ShouldBeNeutral("500 das rotas de pagamento", ControllerErrorExtensions.PAYMENT_SERVER_ERROR_MESSAGE);
    }

    [Fact]
    public void EveryEmailTemplate_ShouldBeNeutral()
    {
        var renderer = new EmailTemplateRenderer(Options.Create(new AppSettings { FrontendBaseUrl = "https://pontua.app" }));

        foreach (var type in Enum.GetValues<EmailType>())
        {
            var content = renderer.Render(type.TemplateName(), "ana@padaria.com", EmailTemplateRendererTests.FullValues(type));
            ShouldBeNeutral($"{type.TemplateName()} (assunto)", content.Subject);
            ShouldBeNeutral($"{type.TemplateName()} (html)", content.Html);
            ShouldBeNeutral($"{type.TemplateName()} (texto)", content.Text);
        }
    }
}
