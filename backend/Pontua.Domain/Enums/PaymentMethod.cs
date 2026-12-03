namespace Pontua.Domain.Enums;

/// <summary>Meio de pagamento (005, FR-004), gravado como <c>smallint</c>. JSON: <c>pix</c>, <c>boleto</c>, <c>creditCard</c>.</summary>
public enum PaymentMethod : short
{
    Pix = 1,
    Boleto = 2,
    CreditCard = 3
}
