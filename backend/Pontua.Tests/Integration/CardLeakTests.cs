using System.Reflection;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Pontua.API.Extensions;
using Pontua.Application.Json;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Models;
using Pontua.DTO.Billing;
using Pontua.DTO.Payments;
using Pontua.DTO.Plans;
using Pontua.Infra.Context;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Integration;

/// <summary>
/// T063 (008; skill pagamento-asaas › testes): nenhum dado de cartão vaza. Roda o checkout com cartão de teste e
/// <c>saveCard</c>, a recusa, o pagamento com o cartão salvo e a troca do cartão das renovações com loggers de captura;
/// depois grava as entidades num <see cref="PontuaContext"/> EF InMemory (sem PostgreSQL real) e serializa as respostas.
/// Número, CVV e token em claro não podem aparecer em logs (inclusive exceções), entidades (exceto o
/// <c>token_encrypted</c>, cifrado), respostas, e-mails enfileirados nem no <c>ToString()</c> dos DTOs de cartão.
/// </summary>
public class CardLeakTests
{
    private const long COMPANY = PlanFixture.COMPANY;
    private const long OWNER = PlanFixture.OWNER_USER;
    private const string NUMBER = "5555555555554444";
    private const string CVV = "987";
    private const string SAVED_TOKEN = "tok_saved_plain";

    private static readonly JsonSerializerOptions JSON = new JsonSerializerOptions(JsonSerializerDefaults.Web).ConfigurePontuaJson();

    private static PaymentInsertInfo TestCard(bool saveCard = false) => new()
    {
        Method = PaymentInsertInfo.METHOD_CREDIT_CARD,
        CreditCard = new CreditCardInfo { HolderName = "ANA SILVA", Number = NUMBER, ExpiryMonth = "12", ExpiryYear = "2035", Ccv = CVV },
        CreditCardHolder = new CreditCardHolderInfo { PostalCode = "01310100", AddressNumber = "100", Phone = "11987654321" },
        SaveCard = saveCard
    };

    /// <summary>Segredos que não podem aparecer em lugar nenhum fora da chamada à porta de pagamento.</summary>
    private static string[] Secrets(PlanFixture plan) =>
        new[] { NUMBER, "5555 5555 5555 4444", CVV, SAVED_TOKEN }
            .Concat(plan.Tokenizations.Select((_, i) => $"{PlanFixture.TOKEN_PREFIX}{i + 1}"))
            .ToArray();

    [Fact]
    public async Task CardData_ShouldNotLeak_ToLogsEntitiesResponsesOrEmails()
    {
        var plan = new PlanFixture(savedCardEnabled: true).WithProvider();
        plan.WithProfile("cus_1");
        var responses = new List<object?>();
        var exceptions = new List<Exception>();

        // 1) Contratação com cartão e "salvar este cartão" (aprovada).
        responses.Add(await plan.Service.ChangeAsync(COMPANY, OWNER,
            new PlanChangeInsertInfo { Plan = "team", BillingPeriod = "monthly", Payment = TestCard(saveCard: true) }));
        plan.SavedCard.Should().NotBeNull("o cenário precisa salvar o cartão");

        // 2) Upgrade recusado com o cartão digitado.
        plan.CardOutcome = GatewayCardOutcome.Refused;
        try
        {
            await plan.Service.ChangeAsync(COMPANY, OWNER,
                new PlanChangeInsertInfo { Plan = "business", BillingPeriod = "monthly", Payment = TestCard() });
        }
        catch (DomainException ex)
        {
            exceptions.Add(ex);
            responses.Add(ControllerErrorExtensions.ToErrorResult(ex));
        }

        // 3) Renovação paga com o cartão salvo (token em claro só na requisição).
        plan.CardOutcome = GatewayCardOutcome.Approved;
        plan.WithSavedCard(customerId: "cus_1", token: SAVED_TOKEN);
        var renewal = plan.AddPayment(kind: PaymentKind.Renewal, method: PaymentMethod.Pix);
        renewal.ProviderSubscriptionId = plan.Subscription.ProviderSubscriptionId;
        responses.Add(await plan.BillingService.PayAsync(COMPANY, OWNER, renewal.PaymentId,
            new PaymentInsertInfo { Method = PaymentInsertInfo.METHOD_CREDIT_CARD, UseSavedCard = true }));

        // 4) Troca do cartão das renovações com dados inválidos (rejeitados pela instituição).
        plan.CardOutcome = GatewayCardOutcome.Invalid;
        var invalid = TestCard();
        try
        {
            await plan.Service.ChangePaymentMethodAsync(COMPANY, OWNER, new PaymentMethodInsertInfo
            {
                Method = invalid.Method, CreditCard = invalid.CreditCard, CreditCardHolder = invalid.CreditCardHolder
            });
        }
        catch (DomainException ex)
        {
            exceptions.Add(ex);
            responses.Add(ControllerErrorExtensions.ToErrorResult(ex));
        }

        responses.Add(await plan.Service.GetOverviewAsync(COMPANY, OWNER));
        responses.Add(await plan.SavedCards.GetAsync(COMPANY, OWNER));
        responses.Add(await plan.BillingService.ListPaymentsAsync(COMPANY, OWNER));

        var secrets = Secrets(plan);
        secrets.Should().Contain("tok_test_1", "a tokenização aconteceu");

        // Logs (mensagens formatadas, com a mensagem das exceções logadas).
        foreach (var message in plan.AllLogMessages)
            ShouldNotContainSecrets("log", message, secrets);
        foreach (var exception in exceptions)
            ShouldNotContainSecrets("exceção", exception.ToString(), secrets);

        // Respostas (JSON da API).
        foreach (var response in responses)
            ShouldNotContainSecrets("resposta", JsonSerializer.Serialize(response, response?.GetType() ?? typeof(object), JSON), secrets);

        // E-mails enfileirados.
        foreach (var email in plan.Enqueued)
            ShouldNotContainSecrets("e-mail", string.Join("|", email.Values.Values), secrets);

        // Entidades gravadas no banco (EF InMemory): todas as colunas de texto, exceto o token cifrado.
        await AssertEntitiesAsync(plan, secrets);
    }

    [Fact]
    public void CardDtos_ToString_ShouldBeMasked()
    {
        var card = TestCard(saveCard: true);
        var gatewayCard = new GatewayCreditCard { HolderName = "ANA SILVA", Number = NUMBER, ExpiryMonth = "12", ExpiryYear = "2035", Ccv = CVV };
        var holder = new GatewayCardHolder { Name = "Ana", CpfCnpj = PlanFixture.VALID_CPF, PostalCode = "01310100" };
        var objects = new object[]
        {
            card, card.CreditCard!, gatewayCard, holder,
            new GatewayCardPayment { CreditCard = gatewayCard, Holder = holder, Token = SAVED_TOKEN, RemoteIp = PlanFixture.CLIENT_IP },
            new GatewayTokenizeRequest { CustomerId = "cus_1", CreditCard = gatewayCard, Holder = holder, RemoteIp = PlanFixture.CLIENT_IP },
            new GatewayCardToken { Token = SAVED_TOKEN, CardBrand = "MASTERCARD", CardLast4 = "4444" },
            new PreparedCard { Card = new GatewayCardPayment { Token = SAVED_TOKEN }, NewToken = new GatewayCardToken { Token = SAVED_TOKEN } }
        };

        foreach (var value in objects)
            ShouldNotContainSecrets($"{value.GetType().Name}.ToString()", value.ToString() ?? string.Empty,
                new[] { NUMBER, CVV, SAVED_TOKEN, PlanFixture.VALID_CPF });
    }

    private static async Task AssertEntitiesAsync(PlanFixture plan, string[] secrets)
    {
        var options = new DbContextOptionsBuilder<PontuaContext>().UseInMemoryDatabase($"card-leak-{Guid.NewGuid():N}").Options;
        await using (var context = new PontuaContext(options))
        {
            context.CompanySubscriptions.Add(plan.Subscription);
            context.CompanyBillingProfiles.Add(plan.Profile!);
            context.Payments.AddRange(plan.Payments);
            context.PlanChanges.AddRange(plan.Changes);
            context.PaymentWebhookEvents.AddRange(plan.WebhookEvents);
            if (plan.SavedCard != null)
                context.CompanySavedCards.Add(plan.SavedCard);
            await context.SaveChangesAsync();
        }

        await using var reader = new PontuaContext(options);
        var rows = new List<object>();
        rows.AddRange(await reader.CompanySubscriptions.AsNoTracking().ToListAsync());
        rows.AddRange(await reader.CompanyBillingProfiles.AsNoTracking().ToListAsync());
        rows.AddRange(await reader.Payments.AsNoTracking().ToListAsync());
        rows.AddRange(await reader.PlanChanges.AsNoTracking().ToListAsync());
        rows.AddRange(await reader.PaymentWebhookEvents.AsNoTracking().ToListAsync());
        var savedCards = await reader.CompanySavedCards.AsNoTracking().ToListAsync();
        rows.AddRange(savedCards);
        savedCards.Should().ContainSingle();
        rows.Count.Should().BeGreaterThan(3);

        foreach (var row in rows)
        {
            foreach (var property in row.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
                         .Where(p => p.PropertyType == typeof(string) && p.Name != nameof(CompanySavedCard.TokenEncrypted)))
            {
                var value = property.GetValue(row) as string;
                if (string.IsNullOrEmpty(value))
                    continue;
                ShouldNotContainSecrets($"{row.GetType().Name}.{property.Name}", value, secrets);
            }
        }

        // O token cifrado não é o token em claro.
        foreach (var card in savedCards)
            ShouldNotContainSecrets("token_encrypted", card.TokenEncrypted, secrets);
    }

    private static void ShouldNotContainSecrets(string where, string text, IEnumerable<string> secrets)
    {
        foreach (var secret in secrets)
            text.Should().NotContain(secret, $"{where} não pode conter dados de cartão");
    }
}
