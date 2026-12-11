using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Pontua.DTO.Payments;
using Pontua.DTO.Settings;
using Pontua.Infra.AppServices;

namespace Pontua.Tests.Infra;

/// <summary>
/// Adaptador dos avisos do Asaas (008, T035/T038): header <c>asaas-access-token</c> comparado em tempo constante e
/// corpo do Asaas convertido no aviso neutro.
/// </summary>
public class AsaasWebhookAppServiceTests
{
    private const string TOKEN = "webhook-token-de-teste";

    private static AsaasWebhookAppService CreateSut(string configured = TOKEN) =>
        new(Options.Create(new AsaasSettings { WebhookToken = configured }));

    private static byte[] Event(string id, string type, string paymentId = "pay_old1", string status = "RECEIVED") =>
        Encoding.UTF8.GetBytes($$"""
        { "id": "{{id}}", "event": "{{type}}", "dateCreated": "2026-12-03 10:00:00",
          "payment": { "id": "{{paymentId}}", "subscription": "sub_old1", "status": "{{status}}", "value": 39.9,
                       "customer": "cus_1", "externalReference": "company:3" } }
        """);

    [Fact]
    public void TokenHeader_ShouldBeTheProviderHeader()
    {
        CreateSut().TokenHeaderName.Should().Be("asaas-access-token");
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("token-errado", false)]
    [InlineData("webhook-token-de-test", false)]
    [InlineData(TOKEN, true)]
    public void IsAuthentic_ShouldCompareTheToken(string? presented, bool expected)
    {
        CreateSut().IsAuthentic(presented).Should().Be(expected);
    }

    [Fact]
    public void IsAuthentic_ShouldRefuse_WhenNoTokenIsConfigured()
    {
        CreateSut(configured: "").IsAuthentic("").Should().BeFalse();
    }

    [Fact]
    public void Parse_ShouldProduceANeutralEvent()
    {
        var info = CreateSut().Parse(Event("evt_1", "PAYMENT_RECEIVED"));

        info.Should().BeEquivalentTo(new PaymentWebhookInfo
        {
            ProviderEventId = "evt_1", Event = "PAYMENT_RECEIVED", ProviderPaymentId = "pay_old1",
            ProviderSubscriptionId = "sub_old1", Status = "confirmed", ReleasesAccess = true, AmountCents = 3990
        });
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ não é json")]
    [InlineData("null")]
    public void Parse_InvalidBody_ShouldReturnNull(string body)
    {
        CreateSut().Parse(Encoding.UTF8.GetBytes(body)).Should().BeNull();
    }
}
