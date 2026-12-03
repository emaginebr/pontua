namespace Pontua.Domain.Enums;

/// <summary>Periodicidade da cobrança, gravada como <c>smallint</c>; o valor é a duração em meses (R-09).</summary>
public enum BillingPeriod : short
{
    Monthly = 1,
    Yearly = 12
}
