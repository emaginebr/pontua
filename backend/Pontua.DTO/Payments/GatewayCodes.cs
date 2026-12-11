namespace Pontua.DTO.Payments;

/// <summary>
/// Códigos da porta de pagamento (R-02), iguais aos do JSON da API: o domínio converte para os enums
/// <c>PaymentStatus</c>/<c>PaymentMethod</c> sem conhecer o provedor.
/// </summary>
public static class GatewayCodes
{
    public const string STATUS_PENDING = "pending";
    public const string STATUS_CONFIRMED = "confirmed";
    public const string STATUS_OVERDUE = "overdue";
    public const string STATUS_CANCELED = "canceled";
    public const string STATUS_REFUNDED = "refunded";
    public const string STATUS_DECLINED = "declined";

    public const string METHOD_PIX = "pix";
    public const string METHOD_BOLETO = "boleto";
    public const string METHOD_CREDIT_CARD = "creditCard";

    public static readonly IReadOnlyList<string> METHODS = new[] { METHOD_PIX, METHOD_BOLETO, METHOD_CREDIT_CARD };

    /// <summary><c>Mode</c> do gateway e <c>PlanOverview.paymentMode</c> (FR-021).</summary>
    public const string MODE_SIMULATED = "simulated";
    public const string MODE_SANDBOX = "sandbox";
    public const string MODE_PRODUCTION = "production";

    /// <summary>008 (R-07): provedor configurado sem chave — pagamento desligado.</summary>
    public const string MODE_DISABLED = "disabled";

    /// <summary><c>company:{companyId}</c>: liga cliente, assinatura e cobranças do provedor à empresa.</summary>
    public static string CompanyReference(long companyId) => $"company:{companyId}";
}
