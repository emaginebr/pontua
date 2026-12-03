namespace Pontua.DTO.Payments;

/// <summary>Cobrança de um período do plano (FR-020).</summary>
public class PaymentRequest
{
    public long CompanyId { get; set; }

    /// <summary>Código do plano (<c>team</c>, <c>business</c>, <c>unlimited</c>).</summary>
    public string Plan { get; set; } = string.Empty;

    /// <summary><c>monthly</c> ou <c>yearly</c>.</summary>
    public string BillingPeriod { get; set; } = string.Empty;

    public int AmountCents { get; set; }
}
