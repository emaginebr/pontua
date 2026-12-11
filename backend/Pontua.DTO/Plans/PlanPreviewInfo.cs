using System.Text.Json.Serialization;

namespace Pontua.DTO.Plans;

/// <summary>
/// <c>GET plan/preview</c> (008, R-03): cotação da troca com crédito proporcional. Só informativa — o
/// <c>POST plan/change</c> recalcula no servidor.
/// </summary>
public class PlanPreviewInfo
{
    public const string EFFECTIVE_ON_PAYMENT = "on_payment";
    public const string EFFECTIVE_SCHEDULED = "scheduled";

    public const string KIND_CONTRACT = "contract";
    public const string KIND_UPGRADE = "upgrade";
    public const string KIND_PERIOD_CHANGE = "periodChange";
    public const string KIND_DOWNGRADE = "downgrade";
    public const string KIND_FREE = "free";

    /// <summary><c>contract</c>, <c>upgrade</c>, <c>periodChange</c>, <c>downgrade</c> ou <c>free</c>.</summary>
    [JsonPropertyName("changeKind")]
    public string ChangeKind { get; set; } = string.Empty;

    [JsonPropertyName("listAmountCents")]
    public int ListAmountCents { get; set; }

    [JsonPropertyName("prorationCreditCents")]
    public int ProrationCreditCents { get; set; }

    /// <summary>Dias restantes do período vigente que geraram o crédito.</summary>
    [JsonPropertyName("prorationDays")]
    public int ProrationDays { get; set; }

    [JsonPropertyName("totalAmountCents")]
    public int TotalAmountCents { get; set; }

    /// <summary>O total foi elevado ao valor mínimo por cobrança.</summary>
    [JsonPropertyName("minimumApplied")]
    public bool MinimumApplied { get; set; }

    /// <summary><c>on_payment</c> ou <c>scheduled</c>.</summary>
    [JsonPropertyName("effectiveAt")]
    public string EffectiveAt { get; set; } = EFFECTIVE_ON_PAYMENT;

    /// <summary><c>YYYY-MM-DD</c> quando <c>scheduled</c>.</summary>
    [JsonPropertyName("effectiveDate")]
    public DateOnly? EffectiveDate { get; set; }

    [JsonPropertyName("nextChargeAmountCents")]
    public int? NextChargeAmountCents { get; set; }

    [JsonPropertyName("nextChargeDate")]
    public DateOnly? NextChargeDate { get; set; }
}
