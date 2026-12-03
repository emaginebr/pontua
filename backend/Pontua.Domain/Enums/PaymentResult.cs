namespace Pontua.Domain.Enums;

/// <summary>Resultado do pagamento (simulado) registrado no histórico (<c>plan_changes.payment_result</c>).</summary>
public enum PaymentResult : short
{
    NotApplicable = 0,
    Approved = 1,
    Declined = 2
}
