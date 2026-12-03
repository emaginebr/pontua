namespace Pontua.DTO.Plans;

/// <summary>Códigos dos planos, periodicidades e resultados como trafegam no JSON (camelCase).</summary>
public static class PlanCodes
{
    public const string FREE = "free";
    public const string TEAM = "team";
    public const string BUSINESS = "business";
    public const string UNLIMITED = "unlimited";

    public static readonly IReadOnlyList<string> ALL = new[] { FREE, TEAM, BUSINESS, UNLIMITED };

    public const string MONTHLY = "monthly";
    public const string YEARLY = "yearly";

    public static readonly IReadOnlyList<string> BILLING_PERIODS = new[] { MONTHLY, YEARLY };

    /// <summary><see cref="PlanChangeResult.Result"/>: a troca já vale.</summary>
    public const string RESULT_APPLIED = "applied";

    /// <summary><see cref="PlanChangeResult.Result"/>: a troca vale no fim do período atual.</summary>
    public const string RESULT_SCHEDULED = "scheduled";

    /// <summary><see cref="PlanOverview.PaymentMode"/> enquanto não existe o pagamento real (FR-023).</summary>
    public const string PAYMENT_MODE_SIMULATED = "simulated";
}
