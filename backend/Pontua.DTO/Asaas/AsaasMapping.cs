using System.Globalization;
using Pontua.DTO.Payments;

namespace Pontua.DTO.Asaas;

/// <summary>Tradução Asaas ↔ porta de pagamento (R-02, R-05). Puro, sem I/O.</summary>
public static class AsaasMapping
{
    public const string DATE_FORMAT = "yyyy-MM-dd";

    /// <summary>Situação da cobrança no Asaas → código da porta. Estorno e contestação contam como <c>refunded</c> (R-05).</summary>
    public static string ToGatewayStatus(string? asaasStatus, bool deleted = false)
    {
        if (deleted)
            return GatewayCodes.STATUS_CANCELED;
        return asaasStatus switch
        {
            AsaasPaymentStatus.CONFIRMED or AsaasPaymentStatus.RECEIVED or AsaasPaymentStatus.RECEIVED_IN_CASH
                or AsaasPaymentStatus.DUNNING_RECEIVED => GatewayCodes.STATUS_CONFIRMED,
            AsaasPaymentStatus.OVERDUE or AsaasPaymentStatus.DUNNING_REQUESTED => GatewayCodes.STATUS_OVERDUE,
            AsaasPaymentStatus.REFUNDED or AsaasPaymentStatus.REFUND_REQUESTED or AsaasPaymentStatus.REFUND_IN_PROGRESS
                or AsaasPaymentStatus.CHARGEBACK_REQUESTED or AsaasPaymentStatus.CHARGEBACK_DISPUTE
                or AsaasPaymentStatus.AWAITING_CHARGEBACK_REVERSAL => GatewayCodes.STATUS_REFUNDED,
            _ => GatewayCodes.STATUS_PENDING
        };
    }

    /// <summary>
    /// Evento do webhook → situação indicada (nulo = evento registrado e ignorado). <c>PAYMENT_CREATED</c> e
    /// <c>PAYMENT_UPDATED</c> indicam a situação atual da cobrança do corpo.
    /// </summary>
    public static string? ToGatewayStatus(AsaasWebhookEvent webhookEvent)
    {
        var payment = webhookEvent.Payment;
        if (payment == null || string.IsNullOrWhiteSpace(payment.Id))
            return null;
        return webhookEvent.Event switch
        {
            AsaasWebhookEvents.PAYMENT_CONFIRMED or AsaasWebhookEvents.PAYMENT_RECEIVED => GatewayCodes.STATUS_CONFIRMED,
            AsaasWebhookEvents.PAYMENT_OVERDUE => GatewayCodes.STATUS_OVERDUE,
            AsaasWebhookEvents.PAYMENT_DELETED => GatewayCodes.STATUS_CANCELED,
            AsaasWebhookEvents.PAYMENT_REFUNDED or AsaasWebhookEvents.PAYMENT_CHARGEBACK_REQUESTED => GatewayCodes.STATUS_REFUNDED,
            AsaasWebhookEvents.PAYMENT_CREDIT_CARD_CAPTURE_REFUSED or AsaasWebhookEvents.PAYMENT_REPROVED_BY_RISK_ANALYSIS
                => GatewayCodes.STATUS_DECLINED,
            AsaasWebhookEvents.PAYMENT_CREATED or AsaasWebhookEvents.PAYMENT_UPDATED => ToGatewayStatus(payment.Status, payment.Deleted),
            _ => null
        };
    }

    /// <summary>Corpo do webhook → aviso neutro, sem dados pessoais (nome, CPF/CNPJ e e-mail ficam de fora).</summary>
    public static PaymentWebhookInfo ToWebhookInfo(AsaasWebhookEvent webhookEvent)
    {
        var status = ToGatewayStatus(webhookEvent);
        return new PaymentWebhookInfo
        {
            ProviderEventId = webhookEvent.Id?.Trim() ?? string.Empty,
            Event = webhookEvent.Event?.Trim() ?? string.Empty,
            ProviderPaymentId = webhookEvent.Payment?.Id,
            ProviderSubscriptionId = webhookEvent.Payment?.Subscription,
            Status = status,
            ReleasesAccess = status == GatewayCodes.STATUS_CONFIRMED,
            Method = ToGatewayMethod(webhookEvent.Payment?.BillingType),
            AmountCents = webhookEvent.Payment == null ? 0 : ToCents(webhookEvent.Payment.Value),
            DueDate = ParseDate(webhookEvent.Payment?.DueDate)
        };
    }

    public static string? ToGatewayMethod(string? billingType) => billingType switch
    {
        AsaasBillingType.PIX => GatewayCodes.METHOD_PIX,
        AsaasBillingType.BOLETO => GatewayCodes.METHOD_BOLETO,
        AsaasBillingType.CREDIT_CARD => GatewayCodes.METHOD_CREDIT_CARD,
        _ => null
    };

    public static string ToBillingType(string method) => method switch
    {
        GatewayCodes.METHOD_PIX => AsaasBillingType.PIX,
        GatewayCodes.METHOD_BOLETO => AsaasBillingType.BOLETO,
        GatewayCodes.METHOD_CREDIT_CARD => AsaasBillingType.CREDIT_CARD,
        _ => throw new ArgumentOutOfRangeException(nameof(method), method, "Meio de pagamento desconhecido.")
    };

    public static string ToCycle(string billingPeriod) => billingPeriod switch
    {
        "monthly" => AsaasCycle.MONTHLY,
        "yearly" => AsaasCycle.YEARLY,
        _ => throw new ArgumentOutOfRangeException(nameof(billingPeriod), billingPeriod, "Periodicidade desconhecida.")
    };

    public static GatewayPaymentInfo ToGatewayPayment(AsaasPaymentInfo payment) => new()
    {
        ProviderPaymentId = payment.Id,
        ProviderSubscriptionId = payment.Subscription,
        Status = ToGatewayStatus(payment.Status, payment.Deleted),
        Method = ToGatewayMethod(payment.BillingType),
        AmountCents = ToCents(payment.Value),
        DueDate = ParseDate(payment.DueDate),
        CardBrand = NormalizeBrand(payment.CreditCard?.CreditCardBrand),
        CardLast4 = Last4(payment.CreditCard?.CreditCardNumber)
    };

    /// <summary>Assinatura do Asaas → porta (valor, próximo vencimento; removida ou inativa → <c>Inactive</c>).</summary>
    public static GatewaySubscriptionInfo ToGatewaySubscription(AsaasSubscriptionInfo subscription) => new()
    {
        ProviderSubscriptionId = subscription.Id,
        AmountCents = ToCents(subscription.Value),
        NextDueDate = ParseDate(subscription.NextDueDate),
        Inactive = subscription.Deleted || (subscription.Status != null && subscription.Status != "ACTIVE")
    };

    /// <summary>
    /// Situação de uma cobrança no cartão → resultado da porta (008): paga → aprovado; cancelada/recusada/estornada →
    /// recusado; demais (pendente, em análise de risco) → pendente.
    /// </summary>
    public static GatewayCardOutcome ToCardOutcome(string? asaasStatus, bool deleted = false) =>
        ToGatewayStatus(asaasStatus, deleted) switch
        {
            GatewayCodes.STATUS_CONFIRMED => GatewayCardOutcome.Approved,
            GatewayCodes.STATUS_CANCELED or GatewayCodes.STATUS_DECLINED or GatewayCodes.STATUS_REFUNDED => GatewayCardOutcome.Refused,
            _ => GatewayCardOutcome.Pending
        };

    /// <summary>Cartão da porta → <c>creditCard</c> do Asaas (só dígitos no número; ano com 4 dígitos; mês com 2).</summary>
    public static AsaasCreditCardInfo? ToAsaasCard(GatewayCreditCard? card) => card == null
        ? null
        : new AsaasCreditCardInfo
        {
            HolderName = card.HolderName.Trim(),
            Number = OnlyDigits(card.Number),
            ExpiryMonth = OnlyDigits(card.ExpiryMonth).PadLeft(2, '0'),
            ExpiryYear = FourDigitYear(card.ExpiryYear),
            Ccv = OnlyDigits(card.Ccv)
        };

    /// <summary>Titular da porta → <c>creditCardHolderInfo</c> do Asaas (documento, CEP e telefone só com dígitos).</summary>
    public static AsaasCreditCardHolderInfo? ToAsaasHolder(GatewayCardHolder? holder) => holder == null
        ? null
        : new AsaasCreditCardHolderInfo
        {
            Name = holder.Name.Trim(),
            Email = holder.Email.Trim(),
            CpfCnpj = OnlyDigits(holder.CpfCnpj),
            PostalCode = OnlyDigits(holder.PostalCode),
            AddressNumber = holder.AddressNumber.Trim(),
            AddressComplement = string.IsNullOrWhiteSpace(holder.AddressComplement) ? null : holder.AddressComplement.Trim(),
            Phone = string.IsNullOrWhiteSpace(holder.Phone) ? null : OnlyDigits(holder.Phone),
            MobilePhone = string.IsNullOrWhiteSpace(holder.Phone) ? null : OnlyDigits(holder.Phone)
        };

    /// <summary>Bandeira em maiúsculas (ex.: <c>VISA</c>) ou nulo.</summary>
    public static string? NormalizeBrand(string? brand) =>
        string.IsNullOrWhiteSpace(brand) ? null : brand.Trim().ToUpperInvariant();

    /// <summary>Últimos 4 dígitos (o Asaas devolve só o final) ou nulo.</summary>
    public static string? Last4(string? number)
    {
        var digits = OnlyDigits(number);
        return digits.Length >= 4 ? digits[^4..] : null;
    }

    /// <summary>Ano com 2 dígitos → 20xx; 4 dígitos mantidos.</summary>
    public static string FourDigitYear(string? year)
    {
        var digits = OnlyDigits(year);
        return digits.Length == 2 ? "20" + digits : digits;
    }

    public static string OnlyDigits(string? value) =>
        value == null ? string.Empty : new string(value.Where(char.IsAsciiDigit).ToArray());

    public static decimal ToReais(int cents) => Math.Round(cents / 100m, 2, MidpointRounding.AwayFromZero);

    public static int ToCents(decimal reais) => (int)Math.Round(reais * 100m, 0, MidpointRounding.AwayFromZero);

    public static string FormatDate(DateOnly date) => date.ToString(DATE_FORMAT, CultureInfo.InvariantCulture);

    public static DateOnly? ParseDate(string? value) =>
        DateOnly.TryParseExact(value, DATE_FORMAT, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    /// <summary><c>yyyy-MM-dd HH:mm:ss</c> (ou só a data) → instante sem fuso.</summary>
    public static DateTime? ParseDateTime(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var formats = new[] { "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss", DATE_FORMAT };
        return DateTime.TryParseExact(value.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified)
            : null;
    }
}
