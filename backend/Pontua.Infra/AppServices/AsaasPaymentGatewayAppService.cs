using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pontua.DTO.Asaas;
using Pontua.DTO.Payments;
using Pontua.DTO.Settings;
using Pontua.Infra.Interfaces.AppServices;

namespace Pontua.Infra.AppServices;

/// <summary>
/// Porta de pagamento sobre o Asaas (005, R-02/R-03/R-04): uma assinatura recorrente por plano pago
/// (<c>externalReference = company:{id}</c>); cartão sem dados de cartão (o pagador digita na fatura do Asaas).
/// Falhas do Asaas viram <see cref="PaymentGatewayFailureException"/> (400 → recusa com campo; resto → indisponível).
/// </summary>
public class AsaasPaymentGatewayAppService : IPaymentGatewayAppService
{
    public const string NO_FIRST_PAYMENT_MESSAGE = "O Asaas não gerou a primeira cobrança da assinatura.";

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
            ExternalReference = GatewayCodes.CompanyReference(request.CompanyId)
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
            throw new ArgumentException("Cliente do Asaas obrigatório na assinatura.", nameof(request));

        var subscription = await _asaas.CreateSubscriptionAsync(new AsaasSubscriptionRequest
        {
            Customer = request.CustomerId,
            BillingType = AsaasMapping.ToBillingType(request.Method),
            Value = AsaasMapping.ToReais(request.AmountCents),
            NextDueDate = AsaasMapping.FormatDate(request.NextDueDate),
            Cycle = AsaasMapping.ToCycle(request.BillingPeriod),
            Description = request.Description,
            ExternalReference = GatewayCodes.CompanyReference(request.CompanyId)
        });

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
        return new GatewaySubscriptionResult { ProviderSubscriptionId = subscription.Id, FirstPayment = payment };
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
            var payment = await _asaas.GetPaymentAsync(providerPaymentId);
            if (!string.IsNullOrEmpty(boleto.IdentificationField))
                instructions.Boleto = new GatewayBoletoInstructions
                {
                    IdentificationField = boleto.IdentificationField,
                    BankSlipUrl = payment?.BankSlipUrl
                };
        }

        return instructions;
    });

    /// <summary>O Asaas renova pela assinatura recorrente (R-03): nada a cobrar na virada.</summary>
    public Task<GatewayPaymentInfo?> ChargeRenewalAsync(GatewaySubscriptionRequest request) =>
        Task.FromResult<GatewayPaymentInfo?>(null);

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

    /// <summary>Traduz <see cref="AsaasException"/> para a falha da porta (400 → recusa com campo; resto → indisponível).</summary>
    private static async Task<T> CallAsync<T>(Func<Task<T>> call)
    {
        try
        {
            return await call();
        }
        catch (AsaasException ex) when (ex.StatusCode == System.Net.HttpStatusCode.BadRequest)
        {
            throw new PaymentGatewayFailureException(PaymentGatewayFailureKind.Rejected,
                ex.Description ?? "O serviço de pagamento recusou os dados.", FieldOf(ex.ErrorCodes), ex);
        }
        catch (AsaasException ex)
        {
            throw new PaymentGatewayFailureException(PaymentGatewayFailureKind.Unavailable, ex.Message, inner: ex);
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
