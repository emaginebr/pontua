using Microsoft.Extensions.Logging;
using Pontua.Domain.Enums;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.DTO.Billing;
using Pontua.DTO.Payments;
using Pontua.Infra.Interfaces.AppServices;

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

    /// <summary>Código JSON de <see cref="PaymentStatus.Review"/> (valor pago diferente do cobrado, 008).</summary>
    public const string STATUS_REVIEW = "review";

    /// <summary>Código de situação da porta → enum; desconhecido → <see cref="PaymentStatus.Pending"/>.</summary>
    public static PaymentStatus ParseStatus(string? value) => value switch
    {
        GatewayCodes.STATUS_CONFIRMED => PaymentStatus.Confirmed,
        GatewayCodes.STATUS_OVERDUE => PaymentStatus.Overdue,
        GatewayCodes.STATUS_CANCELED => PaymentStatus.Canceled,
        GatewayCodes.STATUS_REFUNDED => PaymentStatus.Refunded,
        GatewayCodes.STATUS_DECLINED => PaymentStatus.Declined,
        STATUS_REVIEW => PaymentStatus.Review,
        _ => PaymentStatus.Pending
    };

    public static PaymentInfo ToInfo(Payment payment, ICompanyClock clock, string timeZone) =>
        Fill(new PaymentInfo(), payment, clock, timeZone);

    public static PaymentDetailInfo ToDetail(Payment payment, ICompanyClock clock, string timeZone) =>
        Fill(new PaymentDetailInfo(), payment, clock, timeZone);

    /// <summary>
    /// Modelo → DTO neutro (008): nunca expõe <c>provider_*</c>, URLs ou o nome do provedor; o cartão sai só como
    /// bandeira + final.
    /// </summary>
    private static T Fill<T>(T info, Payment payment, ICompanyClock clock, string timeZone) where T : PaymentInfo
    {
        info.PaymentId = payment.PaymentId;
        info.Kind = ApiText.Of(payment.Kind);
        info.Plan = PlanCatalog.CodeOf(payment.Plan);
        info.BillingPeriod = PlanCatalog.CodeOf(payment.BillingPeriod)!;
        // Cobranças anteriores à 008 sem preço cheio gravado: o cheio é o próprio valor cobrado.
        info.ListAmountCents = payment.ListAmountCents > 0 ? payment.ListAmountCents : payment.AmountCents;
        info.ProrationCreditCents = payment.ProrationCreditCents;
        info.AmountCents = payment.AmountCents;
        info.Method = CodeOf(payment.Method);
        info.Card = payment.Method == PaymentMethod.CreditCard ? CardInfo.From(payment.CardBrand, payment.CardLast4) : null;
        info.PaidWithSavedCard = payment.PaidWithSavedCard;
        info.Status = ApiText.Of(payment.Status);
        info.DueDate = payment.DueDate;
        info.ConfirmedAt = payment.ConfirmedAt;
        info.PeriodStart = payment.PeriodStart == null ? null : clock.LocalDate(payment.PeriodStart.Value, timeZone);
        info.PeriodEnd = payment.PeriodEnd == null ? null : clock.LocalDate(payment.PeriodEnd.Value, timeZone);
        info.FailureReason = payment.FailureReason;
        info.CanPay = CanPay(payment);
        info.CanCancel = payment.IsChangeAttempt && payment.IsOpen;
        return info;
    }

    /// <summary>
    /// Cartão digitado do <see cref="PaymentInsertInfo"/> → porta (008). Nome, e-mail e CPF/CNPJ do titular vazios são
    /// completados com os dados de cobrança da empresa (contrato › Bloco de pagamento); CEP, número e telefone vêm sempre
    /// do pedido (já validados). Com <paramref name="savedCardToken"/>, usa o token e ignora o cartão digitado.
    /// </summary>
    public static GatewayCardPayment ToGatewayCard(PaymentInsertInfo info, CompanyBillingProfile profile, string remoteIp,
        string? savedCardToken = null)
    {
        if (!string.IsNullOrWhiteSpace(savedCardToken))
            return new GatewayCardPayment { Token = savedCardToken, RemoteIp = remoteIp };

        var card = info.CreditCard ?? new CreditCardInfo();
        var holder = info.CreditCardHolder ?? new CreditCardHolderInfo();
        return new GatewayCardPayment
        {
            CreditCard = new GatewayCreditCard
            {
                HolderName = card.HolderName?.Trim() ?? string.Empty,
                Number = PaymentCardRules.OnlyDigits(card.Number),
                ExpiryMonth = card.ExpiryMonth?.Trim() ?? string.Empty,
                ExpiryYear = card.ExpiryYear?.Trim() ?? string.Empty,
                Ccv = card.Ccv?.Trim() ?? string.Empty
            },
            Holder = new GatewayCardHolder
            {
                Name = string.IsNullOrWhiteSpace(holder.Name) ? profile.Name : holder.Name.Trim(),
                Email = string.IsNullOrWhiteSpace(holder.Email) ? profile.Email : holder.Email.Trim(),
                CpfCnpj = string.IsNullOrWhiteSpace(holder.CpfCnpj) ? profile.CpfCnpj : PaymentCardRules.OnlyDigits(holder.CpfCnpj),
                PostalCode = PaymentCardRules.OnlyDigits(holder.PostalCode),
                AddressNumber = holder.AddressNumber?.Trim() ?? string.Empty,
                AddressComplement = string.IsNullOrWhiteSpace(holder.AddressComplement) ? null : holder.AddressComplement.Trim(),
                Phone = PaymentCardRules.OnlyDigits(holder.Phone)
            },
            RemoteIp = remoteIp
        };
    }

    /// <summary>Só renovação pendente ou vencida se paga pela rota de pagamento (a tentativa de troca se paga por ela mesma).</summary>
    public static bool CanPay(Payment payment) => payment.Kind == PaymentKind.Renewal && payment.IsOpen;

    /// <summary>
    /// Vencimento da 1ª cobrança (008, R-08 / <c>Payments:BoletoDueDays</c>), em data de Brasília: PIX e cartão no próprio
    /// dia; boleto em <paramref name="boletoDueDays"/> dias corridos (padrão 3).
    /// </summary>
    public static DateOnly FirstDueDate(PaymentMethod method, DateOnly today, int boletoDueDays = DEFAULT_BOLETO_DUE_DAYS) =>
        method == PaymentMethod.Boleto ? today.AddDays(boletoDueDays) : today;

    public const int DEFAULT_BOLETO_DUE_DAYS = 3;

    /// <summary>Padrão de <c>Payments:PixExpirationHours</c>.</summary>
    public const int DEFAULT_PIX_EXPIRATION_HOURS = 24;

    /// <summary>Padrão de <c>Payments:MinimumChargeCents</c> (R$ 5,00).</summary>
    public const int DEFAULT_MINIMUM_CHARGE_CENTS = 500;

    /// <summary>Fuso das datas de cobrança (vencimentos do provedor são datas de Brasília).</summary>
    public const string BRASILIA_TIME_ZONE = "America/Sao_Paulo";

    /// <summary>
    /// Cobrança → DTO com PIX/boleto prontos (cobrança aberta, não cartão); falha do provedor → sem instruções. Validade do
    /// PIX: a do provedor ou, sem ela, <paramref name="pixExpirationHours"/> (padrão 24 h) após a criação, em Brasília.
    /// </summary>
    public static async Task<PaymentDetailInfo> ToDetailWithInstructionsAsync(Payment payment, ICompanyClock clock, string timeZone,
        IPaymentGatewayAppService gateway, ILogger logger, int pixExpirationHours = DEFAULT_PIX_EXPIRATION_HOURS)
    {
        var detail = ToDetail(payment, clock, timeZone);
        if (!payment.IsOpen || payment.Method == PaymentMethod.CreditCard || string.IsNullOrEmpty(payment.ProviderPaymentId))
            return detail;

        try
        {
            var instructions = await gateway.GetPaymentInstructionsAsync(payment.ProviderPaymentId, CodeOf(payment.Method));
            if (payment.Method == PaymentMethod.Pix && instructions.Pix != null)
                detail.Pix = new PixInstructionsInfo
                {
                    CopyPaste = instructions.Pix.Payload,
                    QrCodeImage = instructions.Pix.QrCodeImage,
                    ExpiresAt = instructions.Pix.ExpiresAt
                                ?? clock.ToLocal(payment.CreatedAt.AddHours(pixExpirationHours), BRASILIA_TIME_ZONE)
                };
            if (payment.Method == PaymentMethod.Boleto && instructions.Boleto != null)
                detail.Boleto = new BoletoInstructionsInfo
                {
                    DigitableLine = instructions.Boleto.IdentificationField,
                    // R-02: o PDF sai pela própria API (proxy), nunca pela URL do provedor.
                    PdfUrl = BoletoInstructionsInfo.PdfRoute(payment.CompanyId, payment.PaymentId)
                };
        }
        catch (PaymentGatewayFailureException ex)
        {
            // O app tenta de novo na próxima consulta (polling).
            logger.LogWarning("Instruções da cobrança {PaymentId} indisponíveis no provedor ({Kind}).", payment.PaymentId, ex.Kind);
        }

        return detail;
    }
}
