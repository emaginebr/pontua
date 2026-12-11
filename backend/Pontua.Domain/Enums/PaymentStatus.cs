namespace Pontua.Domain.Enums;

/// <summary>Situação da cobrança (005, <c>payments.status</c>; transições em data-model.md).</summary>
public enum PaymentStatus : short
{
    Pending = 1,
    Confirmed = 2,
    Overdue = 3,
    Canceled = 4,
    Refunded = 5,
    Declined = 6,

    /// <summary>008 (R-04): confirmada com valor diferente do cobrado; nada é liberado (tratada manualmente).</summary>
    Review = 7
}
