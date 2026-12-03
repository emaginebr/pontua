using Pontua.Domain.Enums;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.DTO.Billing;
using Pontua.DTO.Payments;

namespace Pontua.Domain.Services;

/// <summary>Conversões de cobrança: códigos da porta/JSON ↔ enums do domínio e modelo → DTO (datas no fuso da empresa).</summary>
public static class PaymentMapper
{
    /// <summary><c>pix</c>, <c>boleto</c>, <c>creditCard</c> (sem diferenciar maiúsculas) → enum; inválido → nulo.</summary>
    public static PaymentMethod? ParseMethod(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        GatewayCodes.METHOD_PIX => PaymentMethod.Pix,
        GatewayCodes.METHOD_BOLETO => PaymentMethod.Boleto,
        "creditcard" => PaymentMethod.CreditCard,
        _ => null
    };

    /// <summary>Código da porta/JSON (<c>pix</c>, <c>boleto</c>, <c>creditCard</c>).</summary>
    public static string CodeOf(PaymentMethod method) => ApiText.Of(method);

    /// <summary>Código de situação da porta → enum; desconhecido → <see cref="PaymentStatus.Pending"/>.</summary>
    public static PaymentStatus ParseStatus(string? value) => value switch
    {
        GatewayCodes.STATUS_CONFIRMED => PaymentStatus.Confirmed,
        GatewayCodes.STATUS_OVERDUE => PaymentStatus.Overdue,
        GatewayCodes.STATUS_CANCELED => PaymentStatus.Canceled,
        GatewayCodes.STATUS_REFUNDED => PaymentStatus.Refunded,
        GatewayCodes.STATUS_DECLINED => PaymentStatus.Declined,
        _ => PaymentStatus.Pending
    };

    public static PaymentInfo ToInfo(Payment payment, ICompanyClock clock, string timeZone) =>
        Fill(new PaymentInfo(), payment, clock, timeZone);

    public static PaymentDetailInfo ToDetail(Payment payment, ICompanyClock clock, string timeZone) =>
        Fill(new PaymentDetailInfo(), payment, clock, timeZone);

    private static T Fill<T>(T info, Payment payment, ICompanyClock clock, string timeZone) where T : PaymentInfo
    {
        info.PaymentId = payment.PaymentId;
        info.Kind = ApiText.Of(payment.Kind);
        info.Plan = PlanCatalog.CodeOf(payment.Plan);
        info.BillingPeriod = PlanCatalog.CodeOf(payment.BillingPeriod)!;
        info.AmountCents = payment.AmountCents;
        info.Method = CodeOf(payment.Method);
        info.Status = ApiText.Of(payment.Status);
        info.DueDate = payment.DueDate;
        info.ConfirmedAt = payment.ConfirmedAt;
        info.PeriodStart = payment.PeriodStart == null ? null : clock.LocalDate(payment.PeriodStart.Value, timeZone);
        info.PeriodEnd = payment.PeriodEnd == null ? null : clock.LocalDate(payment.PeriodEnd.Value, timeZone);
        info.InvoiceUrl = payment.InvoiceUrl;
        info.FailureReason = payment.FailureReason;
        return info;
    }

    /// <summary>
    /// Vencimento da 1ª cobrança da contratação (R-08): PIX e cartão no próprio dia; boleto em 3 dias úteis (sem
    /// sábado e domingo; feriados ficam a cargo do Asaas).
    /// </summary>
    public static DateOnly FirstDueDate(PaymentMethod method, DateOnly today) =>
        method == PaymentMethod.Boleto ? AddBusinessDays(today, BOLETO_BUSINESS_DAYS) : today;

    public const int BOLETO_BUSINESS_DAYS = 3;

    public static DateOnly AddBusinessDays(DateOnly date, int days)
    {
        var result = date;
        while (days > 0)
        {
            result = result.AddDays(1);
            if (result.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
                days--;
        }

        return result;
    }
}
