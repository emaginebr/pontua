using System.Text.Json.Serialization;

namespace Pontua.DTO.Asaas;

// DTOs da API REST v3 do Asaas (skill dotnet-asaas; 005 R-01, 008 R-01/R-09): JSON camelCase, nulos omitidos, valores
// em reais (decimal, 2 casas) e datas yyyy-MM-dd. Nunca saem da API. Os DTOs com dados de cartão ou token sobrescrevem
// ToString() com "***" e nunca são logados: o cartão passa pela API só na requisição e não é gravado (008, FR-018).

public static class AsaasBillingType
{
    public const string PIX = "PIX";
    public const string BOLETO = "BOLETO";
    public const string CREDIT_CARD = "CREDIT_CARD";

    /// <summary>O pagador escolhe a forma na fatura hospedada — não usado (008: sem redirecionamento).</summary>
    public const string UNDEFINED = "UNDEFINED";
}

/// <summary>Códigos de erro do Asaas tratados pelo Pontua.</summary>
public static class AsaasErrorCodes
{
    /// <summary>Cartão recusado pela operadora/emissor (recusa, não dado inválido): nunca reenviar.</summary>
    public const string INVALID_CREDIT_CARD = "invalid_creditCard";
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

    /// <summary>true = o Asaas não envia e-mail/SMS de cobrança (008, R-06: os e-mails são do Pontua).</summary>
    [JsonPropertyName("notificationDisabled")]
    public bool? NotificationDisabled { get; set; }
}

/// <summary><c>PUT customers/{id}</c> parcial: só liga/desliga as notificações do Asaas (008, R-06).</summary>
public class AsaasCustomerNotificationRequest
{
    [JsonPropertyName("notificationDisabled")]
    public bool NotificationDisabled { get; set; } = true;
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

    /// <summary>Fatura hospedada do Asaas: nunca exposta nem usada (008, sem redirecionamento).</summary>
    [JsonPropertyName("invoiceUrl")]
    public string? InvoiceUrl { get; set; }

    /// <summary>PDF do boleto: só lido no servidor para o proxy <c>boleto.pdf</c> (008, R-02); nunca devolvido.</summary>
    [JsonPropertyName("bankSlipUrl")]
    public string? BankSlipUrl { get; set; }

    [JsonPropertyName("transactionReceiptUrl")]
    public string? TransactionReceiptUrl { get; set; }

    /// <summary>Cartão usado (bandeira, final e token): só bandeira e final saem do adaptador.</summary>
    [JsonPropertyName("creditCard")]
    public AsaasCreditCardResult? CreditCard { get; set; }

    [JsonPropertyName("deleted")]
    public bool Deleted { get; set; }
}

/// <summary>Cartão digitado (<c>creditCard</c>). Nunca logar nem gravar.</summary>
public class AsaasCreditCardInfo
{
    [JsonPropertyName("holderName")]
    public string HolderName { get; set; } = string.Empty;

    [JsonPropertyName("number")]
    public string Number { get; set; } = string.Empty;

    /// <summary>2 dígitos.</summary>
    [JsonPropertyName("expiryMonth")]
    public string ExpiryMonth { get; set; } = string.Empty;

    /// <summary>4 dígitos.</summary>
    [JsonPropertyName("expiryYear")]
    public string ExpiryYear { get; set; } = string.Empty;

    [JsonPropertyName("ccv")]
    public string Ccv { get; set; } = string.Empty;

    public override string ToString() => "***";
}

/// <summary>Titular do cartão (<c>creditCardHolderInfo</c>). Dados pessoais: nunca logar.</summary>
public class AsaasCreditCardHolderInfo
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    /// <summary>Só dígitos.</summary>
    [JsonPropertyName("cpfCnpj")]
    public string CpfCnpj { get; set; } = string.Empty;

    /// <summary>Só dígitos.</summary>
    [JsonPropertyName("postalCode")]
    public string PostalCode { get; set; } = string.Empty;

    [JsonPropertyName("addressNumber")]
    public string AddressNumber { get; set; } = string.Empty;

    [JsonPropertyName("addressComplement")]
    public string? AddressComplement { get; set; }

    [JsonPropertyName("phone")]
    public string? Phone { get; set; }

    [JsonPropertyName("mobilePhone")]
    public string? MobilePhone { get; set; }

    public override string ToString() => "***";
}

/// <summary>Cartão no retorno (cobrança, tokenização): final, bandeira e token. O token só sai cifrado do servidor.</summary>
public class AsaasCreditCardResult
{
    /// <summary>Últimos 4 dígitos.</summary>
    [JsonPropertyName("creditCardNumber")]
    public string? CreditCardNumber { get; set; }

    [JsonPropertyName("creditCardBrand")]
    public string? CreditCardBrand { get; set; }

    /// <summary>Token para cobranças futuras sem o cartão: gravado só cifrado (R-10), nunca logado.</summary>
    [JsonPropertyName("creditCardToken")]
    public string? CreditCardToken { get; set; }

    public override string ToString() => "***";
}

/// <summary><c>POST creditCard/tokenizeCreditCard</c>.</summary>
public class AsaasTokenizeCardRequest
{
    [JsonPropertyName("customer")]
    public string Customer { get; set; } = string.Empty;

    [JsonPropertyName("creditCard")]
    public AsaasCreditCardInfo CreditCard { get; set; } = new();

    [JsonPropertyName("creditCardHolderInfo")]
    public AsaasCreditCardHolderInfo CreditCardHolderInfo { get; set; } = new();

    /// <summary>IP do comprador (obrigatório).</summary>
    [JsonPropertyName("remoteIp")]
    public string RemoteIp { get; set; } = string.Empty;

    public override string ToString() => "***";
}

/// <summary>
/// Dados de cartão para pagar uma cobrança existente (<c>POST payments/{id}/payWithCreditCard</c>) ou trocar o cartão de
/// uma assinatura (<c>PUT subscriptions/{id}/creditCard</c>): cartão digitado + titular, ou o token.
/// </summary>
public class AsaasCreditCardPaymentRequest
{
    [JsonPropertyName("creditCard")]
    public AsaasCreditCardInfo? CreditCard { get; set; }

    [JsonPropertyName("creditCardHolderInfo")]
    public AsaasCreditCardHolderInfo? CreditCardHolderInfo { get; set; }

    [JsonPropertyName("creditCardToken")]
    public string? CreditCardToken { get; set; }

    /// <summary>IP do comprador.</summary>
    [JsonPropertyName("remoteIp")]
    public string? RemoteIp { get; set; }

    public override string ToString() => "***";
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

/// <summary>
/// <c>POST subscriptions</c>. No cartão (008, R-01), vai com <c>creditCard</c> + <c>creditCardHolderInfo</c> (ou
/// <c>creditCardToken</c>) + <c>remoteIp</c>: a 1ª cobrança é capturada na mesma chamada. Sem <c>callback</c> (não há
/// fatura hospedada).
/// </summary>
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

    [JsonPropertyName("creditCard")]
    public AsaasCreditCardInfo? CreditCard { get; set; }

    [JsonPropertyName("creditCardHolderInfo")]
    public AsaasCreditCardHolderInfo? CreditCardHolderInfo { get; set; }

    [JsonPropertyName("creditCardToken")]
    public string? CreditCardToken { get; set; }

    /// <summary>IP do comprador: obrigatório quando há cartão ou token.</summary>
    [JsonPropertyName("remoteIp")]
    public string? RemoteIp { get; set; }

    /// <summary>Leva cartão ou token.</summary>
    [JsonIgnore]
    public bool HasCard => CreditCard != null || !string.IsNullOrWhiteSpace(CreditCardToken);

    public override string ToString() => "***";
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

    /// <summary>Cartão da assinatura (quando o Asaas devolve): só bandeira e final saem do adaptador.</summary>
    [JsonPropertyName("creditCard")]
    public AsaasCreditCardResult? CreditCard { get; set; }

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
