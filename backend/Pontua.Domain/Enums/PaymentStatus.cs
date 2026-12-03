namespace Pontua.Domain.Enums;

/// <summary>Situação da cobrança (005, <c>payments.status</c>; transições em data-model.md).</summary>
public enum PaymentStatus : short
{
    Pending = 1,
    Confirmed = 2,
    Overdue = 3,
    Canceled = 4,
    Refunded = 5,
    Declined = 6
}
