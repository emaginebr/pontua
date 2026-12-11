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

    /// <summary><see cref="Pontua.DTO.Billing.PaymentCheckoutResult.Result"/>: a troca já vale.</summary>
    public const string RESULT_APPLIED = "applied";

    /// <summary><see cref="Pontua.DTO.Billing.PaymentCheckoutResult.Result"/>: a troca vale no fim do período atual.</summary>
    public const string RESULT_SCHEDULED = "scheduled";

    /// <summary><see cref="Pontua.DTO.Billing.PaymentCheckoutResult.Result"/>: aguardando o pagamento (005, 202).</summary>
    public const string RESULT_PENDING = "pending";

    /// <summary><see cref="PlanOverview.PaymentMode"/>: pagamento simulado (dev/testes).</summary>
    public const string PAYMENT_MODE_SIMULATED = "simulated";

    /// <summary><see cref="PlanOverview.PaymentMode"/>: provedor no ambiente de testes (FR-021).</summary>
    public const string PAYMENT_MODE_SANDBOX = "sandbox";

    /// <summary><see cref="PlanOverview.PaymentMode"/>: provedor no ambiente real.</summary>
    public const string PAYMENT_MODE_PRODUCTION = "production";

    /// <summary><see cref="PlanOverview.PaymentMode"/>: pagamento desligado (008, R-07) — ações que cobram dão 503.</summary>
    public const string PAYMENT_MODE_DISABLED = "disabled";
}
