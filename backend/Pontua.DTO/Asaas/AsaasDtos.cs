using System.Text.Json.Serialization;

namespace Pontua.DTO.Asaas;

// DTOs da API REST v3 do Asaas (skill dotnet-asaas, R-01): JSON camelCase, nulos omitidos, valores em reais
// (decimal, 2 casas) e datas yyyy-MM-dd. Não há DTO de dados de cartão: o cartão é digitado só na fatura do Asaas
// (invoiceUrl) e nunca passa pelo Pontua (R-04, FR-023).

public static class AsaasBillingType
{
    public const string PIX = "PIX";
    public const string BOLETO = "BOLETO";
    public const string CREDIT_CARD = "CREDIT_CARD";

    /// <summary>O pagador escolhe a forma na fatura (invoiceUrl).</summary>
    public const string UNDEFINED = "UNDEFINED";
}

public static class AsaasCycle
{
    public const string MONTHLY = "MONTHLY";
    public const string YEARLY = "YEARLY";
}

public static class AsaasPaymentStatus
{
    public const string PENDING = "PENDING";
    public const string AWAITING_RISK_ANALYSIS = "AWAITING_RISK_ANALYSIS";
    public const string CONFIRMED = "CONFIRMED";
    public const string RECEIVED = "RECEIVED";
    public const string RECEIVED_IN_CASH = "RECEIVED_IN_CASH";
    public const string OVERDUE = "OVERDUE";
    public const string REFUND_REQUESTED = "REFUND_REQUESTED";
    public const string REFUND_IN_PROGRESS = "REFUND_IN_PROGRESS";
    public const string REFUNDED = "REFUNDED";
    public const string CHARGEBACK_REQUESTED = "CHARGEBACK_REQUESTED";
    public const string CHARGEBACK_DISPUTE = "CHARGEBACK_DISPUTE";
    public const string AWAITING_CHARGEBACK_REVERSAL = "AWAITING_CHARGEBACK_REVERSAL";
    public const string DUNNING_REQUESTED = "DUNNING_REQUESTED";
    public const string DUNNING_RECEIVED = "DUNNING_RECEIVED";

    /// <summary>Pago para fins do produto (cartão confirmado ou dinheiro recebido).</summary>
    public static bool IsPaid(string? status) =>
        status is CONFIRMED or RECEIVED or RECEIVED_IN_CASH or DUNNING_RECEIVED;
}

/// <summary>Eventos de cobrança enviados pelo webhook.</summary>
public static class AsaasWebhookEvents
{
    public const string PAYMENT_CREATED = "PAYMENT_CREATED";
    public const string PAYMENT_UPDATED = "PAYMENT_UPDATED";
    public const string PAYMENT_CONFIRMED = "PAYMENT_CONFIRMED";
    public const string PAYMENT_RECEIVED = "PAYMENT_RECEIVED";
    public const string PAYMENT_OVERDUE = "PAYMENT_OVERDUE";
    public const string PAYMENT_DELETED = "PAYMENT_DELETED";
    public const string PAYMENT_REFUNDED = "PAYMENT_REFUNDED";
    public const string PAYMENT_CHARGEBACK_REQUESTED = "PAYMENT_CHARGEBACK_REQUESTED";
    public const string PAYMENT_CREDIT_CARD_CAPTURE_REFUSED = "PAYMENT_CREDIT_CARD_CAPTURE_REFUSED";
    public const string PAYMENT_REPROVED_BY_RISK_ANALYSIS = "PAYMENT_REPROVED_BY_RISK_ANALYSIS";
}

public class AsaasCustomerRequest
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Só dígitos.</summary>
    [JsonPropertyName("cpfCnpj")]
    public string CpfCnpj { get; set; } = string.Empty;

    [JsonPropertyName("email")]
    public string? Email { get; set; }

    /// <summary><c>company:{companyId}</c>: liga o cliente à empresa do Pontua.</summary>
    [JsonPropertyName("externalReference")]
    public string? ExternalReference { get; set; }

    /// <summary>true = o Asaas não envia e-mail/SMS de cobrança. O Pontua usa os e-mails do Asaas (falso/omitido).</summary>
    [JsonPropertyName("notificationDisabled")]
    public bool? NotificationDisabled { get; set; }
}

public class AsaasCustomerInfo
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("cpfCnpj")]
    public string? CpfCnpj { get; set; }

    [JsonPropertyName("email")]
    public string? Email { get; set; }

    [JsonPropertyName("externalReference")]
    public string? ExternalReference { get; set; }

    [JsonPropertyName("deleted")]
    public bool Deleted { get; set; }
}

public class AsaasListResponse<T>
{
    [JsonPropertyName("hasMore")]
    public bool HasMore { get; set; }

    [JsonPropertyName("totalCount")]
    public int TotalCount { get; set; }

    [JsonPropertyName("data")]
    public List<T> Data { get; set; } = new();
}

public class AsaasPaymentInfo
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("customer")]
    public string? Customer { get; set; }

    [JsonPropertyName("subscription")]
    public string? Subscription { get; set; }

    [JsonPropertyName("billingType")]
    public string? BillingType { get; set; }

    [JsonPropertyName("status")]
    public string? Status { get; set; }

    [JsonPropertyName("value")]
    public decimal Value { get; set; }

    [JsonPropertyName("netValue")]
    public decimal? NetValue { get; set; }

    [JsonPropertyName("dueDate")]
    public string? DueDate { get; set; }

    [JsonPropertyName("paymentDate")]
    public string? PaymentDate { get; set; }

    [JsonPropertyName("externalReference")]
    public string? ExternalReference { get; set; }

    /// <summary>Fatura do Asaas (PIX, boleto e cartão — o cartão é digitado só nela, R-04).</summary>
    [JsonPropertyName("invoiceUrl")]
    public string? InvoiceUrl { get; set; }

    [JsonPropertyName("bankSlipUrl")]
    public string? BankSlipUrl { get; set; }

    [JsonPropertyName("transactionReceiptUrl")]
    public string? TransactionReceiptUrl { get; set; }

    [JsonPropertyName("deleted")]
    public bool Deleted { get; set; }
}

public class AsaasPixQrCodeInfo
{
    /// <summary>PNG em Base64.</summary>
    [JsonPropertyName("encodedImage")]
    public string? EncodedImage { get; set; }

    /// <summary>PIX copia e cola.</summary>
    [JsonPropertyName("payload")]
    public string? Payload { get; set; }

    /// <summary><c>yyyy-MM-dd HH:mm:ss</c> (horário de Brasília).</summary>
    [JsonPropertyName("expirationDate")]
    public string? ExpirationDate { get; set; }
}

public class AsaasBoletoInfo
{
    /// <summary>Linha digitável.</summary>
    [JsonPropertyName("identificationField")]
    public string? IdentificationField { get; set; }

    [JsonPropertyName("nossoNumero")]
    public string? NossoNumero { get; set; }

    [JsonPropertyName("barCode")]
    public string? BarCode { get; set; }
}

public class AsaasRefundRequest
{
    /// <summary>Nulo = estorno total.</summary>
    [JsonPropertyName("value")]
    public decimal? Value { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }
}

/// <summary><c>POST subscriptions</c>. Cartão sem dados de cartão: o pagador paga a 1ª cobrança na fatura (R-04).</summary>
public class AsaasSubscriptionRequest
{
    [JsonPropertyName("customer")]
    public string Customer { get; set; } = string.Empty;

    [JsonPropertyName("billingType")]
    public string BillingType { get; set; } = AsaasBillingType.PIX;

    [JsonPropertyName("value")]
    public decimal Value { get; set; }

    /// <summary><c>yyyy-MM-dd</c> da primeira cobrança.</summary>
    [JsonPropertyName("nextDueDate")]
    public string NextDueDate { get; set; } = string.Empty;

    /// <summary><c>MONTHLY</c> ou <c>YEARLY</c> (<see cref="AsaasCycle"/>).</summary>
    [JsonPropertyName("cycle")]
    public string Cycle { get; set; } = AsaasCycle.MONTHLY;

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("externalReference")]
    public string? ExternalReference { get; set; }

    /// <summary>
    /// Retorno automático ao Pontua depois do pagamento na fatura (Pix/cartão). Nulo = campo omitido. O retorno não
    /// confirma pagamento: a confirmação continua pelo webhook/consulta.
    /// </summary>
    [JsonPropertyName("callback")]
    public AsaasCallbackInfo? Callback { get; set; }
}

/// <summary>
/// Objeto <c>callback</c> da API v3 (<c>POST subscriptions</c>/<c>POST payments</c>). <c>successUrl</c> tem no máximo
/// 255 caracteres e precisa estar no domínio cadastrado nos dados comerciais da conta Asaas.
/// </summary>
public class AsaasCallbackInfo
{
    public const int SUCCESS_URL_MAX_LENGTH = 255;

    [JsonPropertyName("successUrl")]
    public string SuccessUrl { get; set; } = string.Empty;

    /// <summary>true = o Asaas redireciona sozinho ao concluir o pagamento na fatura.</summary>
    [JsonPropertyName("autoRedirect")]
    public bool AutoRedirect { get; set; } = true;
}

/// <summary><c>PUT subscriptions/{id}</c>: só os campos informados mudam (nulos omitidos).</summary>
public class AsaasSubscriptionUpdateRequest
{
    [JsonPropertyName("billingType")]
    public string? BillingType { get; set; }

    [JsonPropertyName("value")]
    public decimal? Value { get; set; }

    [JsonPropertyName("cycle")]
    public string? Cycle { get; set; }

    [JsonPropertyName("nextDueDate")]
    public string? NextDueDate { get; set; }

    /// <summary><c>yyyy-MM-dd</c>: a assinatura não gera cobranças depois desta data (downgrade para o Grátis, R-03).</summary>
    [JsonPropertyName("endDate")]
    public string? EndDate { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    /// <summary>true = aplica valor/meio também às cobranças já geradas e pendentes.</summary>
    [JsonPropertyName("updatePendingPayments")]
    public bool? UpdatePendingPayments { get; set; }

    /// <summary>Envia <c>"endDate": null</c> (remove a data final). Não é serializado: o cliente monta o campo.</summary>
    [JsonIgnore]
    public bool ClearEndDate { get; set; }
}

public class AsaasSubscriptionInfo
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("customer")]
    public string? Customer { get; set; }

    [JsonPropertyName("status")]
    public string? Status { get; set; }

    [JsonPropertyName("billingType")]
    public string? BillingType { get; set; }

    [JsonPropertyName("value")]
    public decimal Value { get; set; }

    [JsonPropertyName("cycle")]
    public string? Cycle { get; set; }

    [JsonPropertyName("nextDueDate")]
    public string? NextDueDate { get; set; }

    [JsonPropertyName("endDate")]
    public string? EndDate { get; set; }

    [JsonPropertyName("externalReference")]
    public string? ExternalReference { get; set; }

    [JsonPropertyName("deleted")]
    public bool Deleted { get; set; }
}

/// <summary>Corpo do webhook. Traz dados do pagador: nunca logar nem gravar (R-05, SC-005).</summary>
public class AsaasWebhookEvent
{
    /// <summary><c>evt_…</c>: chave de idempotência (o Asaas reenvia e não garante a ordem).</summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("event")]
    public string Event { get; set; } = string.Empty;

    [JsonPropertyName("dateCreated")]
    public string? DateCreated { get; set; }

    [JsonPropertyName("payment")]
    public AsaasPaymentInfo? Payment { get; set; }
}

public class AsaasErrorItem
{
    [JsonPropertyName("code")]
    public string? Code { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }
}

public class AsaasErrorResponse
{
    [JsonPropertyName("errors")]
    public List<AsaasErrorItem>? Errors { get; set; }
}
