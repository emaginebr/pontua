namespace Pontua.DTO.Payments;

/// <summary>
/// Assinatura recorrente de um plano pago (R-03) ou, no simulado, a cobrança de um período na virada (004). A 1ª
/// cobrança vence em <see cref="NextDueDate"/>.
/// </summary>
public class GatewaySubscriptionRequest
{
    public long CompanyId { get; set; }

    /// <summary>Cliente no provedor; nulo só no simulado.</summary>
    public string? CustomerId { get; set; }

    /// <summary>Código do plano (<c>team</c>, <c>business</c>, <c>unlimited</c>).</summary>
    public string Plan { get; set; } = string.Empty;

    /// <summary><c>monthly</c> ou <c>yearly</c>.</summary>
    public string BillingPeriod { get; set; } = string.Empty;

    public int AmountCents { get; set; }

    /// <summary><c>pix</c>, <c>boleto</c> ou <c>creditCard</c> (<see cref="GatewayCodes"/>).</summary>
    public string Method { get; set; } = GatewayCodes.METHOD_PIX;

    public DateOnly NextDueDate { get; set; }

    public string? Description { get; set; }

    /// <summary>Cartão (digitado ou token) quando <see cref="Method"/> é <c>creditCard</c> (008, R-01): a 1ª cobrança é
    /// capturada na criação da assinatura. Nulo em PIX/boleto.</summary>
    public GatewayCardPayment? Card { get; set; }

    public override string ToString() => $"{Plan}/{BillingPeriod}/{Method}";
}
