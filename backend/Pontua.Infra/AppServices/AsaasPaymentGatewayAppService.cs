using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pontua.DTO.Asaas;
using Pontua.DTO.Payments;
using Pontua.DTO.Settings;
using Pontua.Infra.Interfaces.AppServices;

namespace Pontua.Infra.AppServices;

/// <summary>
/// Porta de pagamento sobre o Asaas (005, R-02/R-03; 008, R-01/R-02/R-06): uma assinatura recorrente por plano pago
/// (<c>externalReference = company:{id}</c>); cartão digitado no Pontua e enviado na criação da assinatura (1ª cobrança
/// capturada na hora), sem fatura hospedada nem redirecionamento. Clientes com <c>notificationDisabled</c> (os e-mails
/// são do Pontua). Falhas do Asaas viram <see cref="PaymentGatewayFailureException"/> com mensagens fixas (400 → recusa;
/// resto → indisponível); recusa de cartão (<c>invalid_creditCard</c>) vira <see cref="GatewayCardOutcome.Refused"/>.
/// Nunca loga dados de cartão, token ou a descrição de erro do Asaas.
/// </summary>
public class AsaasPaymentGatewayAppService : IPaymentGatewayAppService
{
    public const string NO_FIRST_PAYMENT_MESSAGE = "O serviço de pagamento não gerou a primeira cobrança da assinatura.";
    public const string REJECTED_MESSAGE = "O serviço de pagamento recusou os dados.";
    public const string UNAVAILABLE_MESSAGE = "Serviço de pagamento indisponível.";

    private readonly IAsaasAppService _asaas;
    private readonly AsaasSettings _settings;
    private readonly ILogger<AsaasPaymentGatewayAppService> _logger;

    public AsaasPaymentGatewayAppService(IAsaasAppService asaas, IOptions<AsaasSettings> settings,
        ILogger<AsaasPaymentGatewayAppService> logger)
    {
        _asaas = asaas;
        _settings = settings.Value;
        _logger = logger;
    }

    public string Mode => _settings.IsProduction ? GatewayCodes.MODE_PRODUCTION : GatewayCodes.MODE_SANDBOX;

    public Task<string> EnsureCustomerAsync(GatewayCustomerRequest request) => CallAsync(async () =>
    {
        var body = new AsaasCustomerRequest
        {
            Name = request.Name,
            CpfCnpj = request.CpfCnpj,
            Email = request.Email,
            ExternalReference = GatewayCodes.CompanyReference(request.CompanyId),
            // 008 (R-06): o Asaas não manda e-mail/SMS ao pagador; os avisos são do Pontua.
            NotificationDisabled = true
        };

        if (!string.IsNullOrEmpty(request.ExistingCustomerId))
        {
            try
            {
                return (await _asaas.UpdateCustomerAsync(request.ExistingCustomerId, body)).Id;
            }
            catch (AsaasException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                _logger.LogWarning("Cliente {CustomerId} da empresa {CompanyId} não existe mais no Asaas: criando outro.",
                    request.ExistingCustomerId, request.CompanyId);
            }
        }

        // Reaproveita o cliente da empresa (mesmo documento e externalReference) — R-07.
        var reference = GatewayCodes.CompanyReference(request.CompanyId);
        var existing = (await _asaas.FindCustomersByCpfCnpjAsync(request.CpfCnpj))
            .FirstOrDefault(c => string.Equals(c.ExternalReference, reference, StringComparison.Ordinal));
        if (existing != null)
            return (await _asaas.UpdateCustomerAsync(existing.Id, body)).Id;

        return (await _asaas.CreateCustomerAsync(body)).Id;
    });

    public Task<GatewaySubscriptionResult> CreateSubscriptionAsync(GatewaySubscriptionRequest request) => CallAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(request.CustomerId))
            throw new ArgumentException("Cliente do provedor obrigatório na assinatura.", nameof(request));

        var isCard = request.Method == GatewayCodes.METHOD_CREDIT_CARD && request.Card != null;
        var body = new AsaasSubscriptionRequest
        {
            Customer = request.CustomerId,
            BillingType = AsaasMapping.ToBillingType(request.Method),
            Value = AsaasMapping.ToReais(request.AmountCents),
            NextDueDate = AsaasMapping.FormatDate(request.NextDueDate),
            Cycle = AsaasMapping.ToCycle(request.BillingPeriod),
            Description = request.Description,
            ExternalReference = GatewayCodes.CompanyReference(request.CompanyId)
        };
        if (isCard)
            ApplyCard(body, request.Card!);

        AsaasSubscriptionInfo subscription;
        try
        {
            subscription = await _asaas.CreateSubscriptionAsync(body);
        }
        catch (AsaasException ex) when (isCard && ex.IsBadRequest)
        {
            // Recusa do cartão ou dados do cartão rejeitados: a assinatura não foi criada; nunca reenviar.
            var outcome = ex.IsCardRefusal ? GatewayCardOutcome.Refused : GatewayCardOutcome.Invalid;
            _logger.LogInformation("Cartão {Outcome} na assinatura da empresa {CompanyId} (códigos {Codes}).",
                outcome, request.CompanyId, string.Join(",", ex.ErrorCodes));
            return new GatewaySubscriptionResult
            {
                Outcome = outcome,
                FirstPayment = new GatewayPaymentInfo
                {
                    Status = GatewayCodes.STATUS_DECLINED,
                    Method = request.Method,
                    AmountCents = request.AmountCents,
                    DueDate = request.NextDueDate
                }
            };
        }

        List<AsaasPaymentInfo> payments;
        try
        {
            payments = await _asaas.ListSubscriptionPaymentsAsync(subscription.Id);
        }
        catch
        {
            await TryDeleteSubscriptionAsync(subscription.Id);
            throw;
        }

        var first = payments.Where(p => !p.Deleted).OrderBy(p => p.DueDate, StringComparer.Ordinal).FirstOrDefault();
        if (first == null)
        {
            await TryDeleteSubscriptionAsync(subscription.Id);
            throw new PaymentGatewayFailureException(PaymentGatewayFailureKind.Unavailable, NO_FIRST_PAYMENT_MESSAGE);
        }

        var payment = AsaasMapping.ToGatewayPayment(first);
        payment.ProviderSubscriptionId ??= subscription.Id;
        payment.CardBrand ??= AsaasMapping.NormalizeBrand(subscription.CreditCard?.CreditCardBrand);
        payment.CardLast4 ??= AsaasMapping.Last4(subscription.CreditCard?.CreditCardNumber);
        return new GatewaySubscriptionResult
        {
            ProviderSubscriptionId = subscription.Id,
            FirstPayment = payment,
            Outcome = isCard ? AsaasMapping.ToCardOutcome(first.Status, first.Deleted) : GatewayCardOutcome.Pending
        };
    });

    public Task UpdateSubscriptionAsync(string providerSubscriptionId, GatewaySubscriptionUpdate update) => CallAsync(async () =>
    {
        await _asaas.UpdateSubscriptionAsync(providerSubscriptionId, new AsaasSubscriptionUpdateRequest
        {
            Value = update.AmountCents == null ? null : AsaasMapping.ToReais(update.AmountCents.Value),
            Cycle = update.BillingPeriod == null ? null : AsaasMapping.ToCycle(update.BillingPeriod),
            BillingType = update.Method == null ? null : AsaasMapping.ToBillingType(update.Method),
            EndDate = update.EndDate == null ? null : AsaasMapping.FormatDate(update.EndDate.Value),
            NextDueDate = update.NextDueDate == null ? null : AsaasMapping.FormatDate(update.NextDueDate.Value),
            UpdatePendingPayments = update.UpdatePendingPayments ? true : null,
            ClearEndDate = update.ClearEndDate && update.EndDate == null
        });
        return true;
    });

    public Task<GatewaySubscriptionInfo?> GetSubscriptionAsync(string providerSubscriptionId) => CallAsync(async () =>
    {
        var subscription = await _asaas.GetSubscriptionAsync(providerSubscriptionId);
        return subscription == null ? null : AsaasMapping.ToGatewaySubscription(subscription);
    });

    public Task<List<GatewayPaymentInfo>> ListSubscriptionPaymentsAsync(string providerSubscriptionId) => CallAsync(async () =>
        (await _asaas.ListSubscriptionPaymentsAsync(providerSubscriptionId))
            .Where(p => !p.Deleted)
            .Select(p =>
            {
                var payment = AsaasMapping.ToGatewayPayment(p);
                payment.ProviderSubscriptionId ??= providerSubscriptionId;
                return payment;
            })
            .ToList());

    public Task CancelSubscriptionAsync(string providerSubscriptionId) =>
        CallAsync(async () => { await _asaas.DeleteSubscriptionAsync(providerSubscriptionId); return true; });

    public Task<GatewayPaymentInfo?> GetPaymentAsync(string providerPaymentId) => CallAsync(async () =>
    {
        var payment = await _asaas.GetPaymentAsync(providerPaymentId);
        return payment == null ? null : AsaasMapping.ToGatewayPayment(payment);
    });

    public Task CancelPaymentAsync(string providerPaymentId) =>
        CallAsync(async () => { await _asaas.DeletePaymentAsync(providerPaymentId); return true; });

    public Task RefundPaymentAsync(string providerPaymentId) =>
        CallAsync(async () =>
        {
            await _asaas.RefundPaymentAsync(providerPaymentId, new AsaasRefundRequest { Description = "Estorno automático do Pontua." });
            return true;
        });

    public Task<GatewayPaymentInstructions> GetPaymentInstructionsAsync(string providerPaymentId, string method) => CallAsync(async () =>
    {
        var instructions = new GatewayPaymentInstructions();
        if (method == GatewayCodes.METHOD_PIX)
        {
            var pix = await _asaas.GetPixQrCodeAsync(providerPaymentId);
            if (!string.IsNullOrEmpty(pix.Payload))
                instructions.Pix = new GatewayPixInstructions
                {
                    Payload = pix.Payload,
                    QrCodeImage = string.IsNullOrEmpty(pix.EncodedImage) ? null : $"data:image/png;base64,{pix.EncodedImage}",
                    ExpiresAt = AsaasMapping.ParseDateTime(pix.ExpirationDate)
                };
        }
        else if (method == GatewayCodes.METHOD_BOLETO)
        {
            var boleto = await _asaas.GetBoletoAsync(providerPaymentId);
            if (!string.IsNullOrEmpty(boleto.IdentificationField))
                instructions.Boleto = new GatewayBoletoInstructions { IdentificationField = boleto.IdentificationField };
        }

        return instructions;
    });

    /// <summary>O Asaas renova pela assinatura recorrente (R-03): nada a cobrar na virada.</summary>
    public Task<GatewayPaymentInfo?> ChargeRenewalAsync(GatewaySubscriptionRequest request) =>
        Task.FromResult<GatewayPaymentInfo?>(null);

    // ---------- 008: cartão no próprio Pontua ----------

    public Task<GatewayCardToken> TokenizeCardAsync(GatewayTokenizeRequest request) => CallAsync(async () =>
    {
        var result = await _asaas.TokenizeCreditCardAsync(new AsaasTokenizeCardRequest
        {
            Customer = request.CustomerId,
            CreditCard = AsaasMapping.ToAsaasCard(request.CreditCard)!,
            CreditCardHolderInfo = AsaasMapping.ToAsaasHolder(request.Holder)!,
            RemoteIp = request.RemoteIp
        });
        if (string.IsNullOrWhiteSpace(result.CreditCardToken))
            throw new PaymentGatewayFailureException(PaymentGatewayFailureKind.Unavailable, UNAVAILABLE_MESSAGE);

        return new GatewayCardToken
        {
            Token = result.CreditCardToken,
            CardBrand = AsaasMapping.NormalizeBrand(result.CreditCardBrand),
            CardLast4 = AsaasMapping.Last4(result.CreditCardNumber)
        };
    });

    public Task<GatewayCardResult> PayWithCardAsync(string providerPaymentId, GatewayCardPayment card) => CallAsync(async () =>
    {
        try
        {
            var payment = await _asaas.PayWithCreditCardAsync(providerPaymentId, ToCardRequest(card));
            var info = AsaasMapping.ToGatewayPayment(payment);
            return new GatewayCardResult
            {
                Outcome = AsaasMapping.ToCardOutcome(payment.Status, payment.Deleted),
                Payment = info,
                CardBrand = info.CardBrand,
                CardLast4 = info.CardLast4
            };
        }
        catch (AsaasException ex) when (ex.IsBadRequest)
        {
            return CardRejection(ex, "cobrança", providerPaymentId);
        }
    });

    public Task<GatewayCardResult> UpdateSubscriptionCardAsync(string providerSubscriptionId, GatewayCardPayment card) => CallAsync(async () =>
    {
        try
        {
            var subscription = await _asaas.UpdateSubscriptionCreditCardAsync(providerSubscriptionId, ToCardRequest(card));
            return new GatewayCardResult
            {
                Outcome = GatewayCardOutcome.Approved,
                CardBrand = AsaasMapping.NormalizeBrand(subscription.CreditCard?.CreditCardBrand),
                CardLast4 = AsaasMapping.Last4(subscription.CreditCard?.CreditCardNumber)
            };
        }
        catch (AsaasException ex) when (ex.IsBadRequest)
        {
            return CardRejection(ex, "assinatura", providerSubscriptionId);
        }
    });

    public Task<byte[]?> GetBankSlipPdfAsync(string providerPaymentId) => CallAsync(async () =>
    {
        var payment = await _asaas.GetPaymentAsync(providerPaymentId);
        if (payment == null || payment.Deleted || payment.BillingType != AsaasBillingType.BOLETO
            || string.IsNullOrWhiteSpace(payment.BankSlipUrl))
            return null;
        return (byte[]?)await _asaas.DownloadBankSlipAsync(payment.BankSlipUrl);
    });

    public Task DisableCustomerNotificationsAsync(string providerCustomerId) =>
        CallAsync(async () => { await _asaas.UpdateCustomerNotificationsAsync(providerCustomerId, true); return true; });

    // ---------- Auxiliares ----------

    private static void ApplyCard(AsaasSubscriptionRequest body, GatewayCardPayment card)
    {
        if (card.UsesToken)
            body.CreditCardToken = card.Token;
        else
        {
            body.CreditCard = AsaasMapping.ToAsaasCard(card.CreditCard);
            body.CreditCardHolderInfo = AsaasMapping.ToAsaasHolder(card.Holder);
        }

        body.RemoteIp = card.RemoteIp;
    }

    private static AsaasCreditCardPaymentRequest ToCardRequest(GatewayCardPayment card) => card.UsesToken
        ? new AsaasCreditCardPaymentRequest { CreditCardToken = card.Token, RemoteIp = card.RemoteIp }
        : new AsaasCreditCardPaymentRequest
        {
            CreditCard = AsaasMapping.ToAsaasCard(card.CreditCard),
            CreditCardHolderInfo = AsaasMapping.ToAsaasHolder(card.Holder),
            RemoteIp = card.RemoteIp
        };

    private GatewayCardResult CardRejection(AsaasException ex, string target, string providerId)
    {
        var outcome = ex.IsCardRefusal ? GatewayCardOutcome.Refused : GatewayCardOutcome.Invalid;
        _logger.LogInformation("Cartão {Outcome} na {Target} {ProviderId} (códigos {Codes}).",
            outcome, target, providerId, string.Join(",", ex.ErrorCodes));
        return new GatewayCardResult { Outcome = outcome };
    }

    private async Task TryDeleteSubscriptionAsync(string subscriptionId)
    {
        try
        {
            await _asaas.DeleteSubscriptionAsync(subscriptionId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Falha ao remover a assinatura incompleta {SubscriptionId} no Asaas.", subscriptionId);
        }
    }

    /// <summary>
    /// Traduz <see cref="AsaasException"/> para a falha da porta: 400 → recusa (mensagem fixa, campo pelo código, nunca a
    /// descrição do Asaas — 008, FR-016); resto → indisponível.
    /// </summary>
    private static async Task<T> CallAsync<T>(Func<Task<T>> call)
    {
        try
        {
            return await call();
        }
        catch (AsaasException ex) when (ex.IsBadRequest)
        {
            throw new PaymentGatewayFailureException(PaymentGatewayFailureKind.Rejected, REJECTED_MESSAGE, FieldOf(ex.ErrorCodes), ex);
        }
        catch (AsaasException ex)
        {
            throw new PaymentGatewayFailureException(PaymentGatewayFailureKind.Unavailable, UNAVAILABLE_MESSAGE, inner: ex);
        }
    }

    /// <summary>Código do Asaas → campo do Pontua (<c>invalid_cpfCnpj</c> → <c>cpfCnpj</c>, <c>invalid_email</c> → <c>email</c>).</summary>
    public static string? FieldOf(IEnumerable<string> codes)
    {
        foreach (var code in codes)
        {
            if (code.Contains("cpfCnpj", StringComparison.OrdinalIgnoreCase))
                return "cpfCnpj";
            if (code.Contains("email", StringComparison.OrdinalIgnoreCase))
                return "email";
            if (code.Contains("name", StringComparison.OrdinalIgnoreCase))
                return "name";
        }

        return null;
    }
}
