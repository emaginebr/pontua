namespace Pontua.DTO.Payments;

/// <summary>Cobrança no provedor, já traduzida para os códigos da porta (<see cref="GatewayCodes"/>).</summary>
public class GatewayPaymentInfo
{
    /// <summary><c>pay_…</c> (simulado: <c>sim-…</c>).</summary>
    public string ProviderPaymentId { get; set; } = string.Empty;

    /// <summary><c>sub_…</c> a que a cobrança pertence.</summary>
    public string? ProviderSubscriptionId { get; set; }

    /// <summary><c>pending</c>, <c>confirmed</c>, <c>overdue</c>, <c>canceled</c>, <c>refunded</c> ou <c>declined</c>.</summary>
    public string Status { get; set; } = GatewayCodes.STATUS_PENDING;

    /// <summary><c>pix</c>, <c>boleto</c>, <c>creditCard</c> ou nulo (desconhecido).</summary>
    public string? Method { get; set; }

    public int AmountCents { get; set; }
    public DateOnly? DueDate { get; set; }

    /// <summary>Bandeira (maiúsculas) do cartão usado (008); nula fora do cartão.</summary>
    public string? CardBrand { get; set; }

    /// <summary>Últimos 4 dígitos do cartão usado (008).</summary>
    public string? CardLast4 { get; set; }

    /// <summary>Motivo legível da recusa (sem dados pessoais).</summary>
    public string? FailureReason { get; set; }
}
