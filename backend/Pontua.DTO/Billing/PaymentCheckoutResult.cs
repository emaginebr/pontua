using System.Text.Json.Serialization;
using Pontua.DTO.Plans;

namespace Pontua.DTO.Billing;

/// <summary>
/// Resultado de uma ação que cobra (008, contracts/api.md): <c>applied</c> (cartão aprovado na hora, 200) ou
/// <c>pending</c> (PIX/boleto ou cartão em análise, 202), com a cobrança e o plano atualizado.
/// </summary>
public class PaymentCheckoutResult
{
    public const string CARD_SAVED_MESSAGE = "Cartão salvo para as próximas compras.";
    public const string CARD_NOT_SAVED_MESSAGE = "Não foi possível salvar o cartão. A compra foi concluída normalmente.";

    /// <summary><c>applied</c>, <c>pending</c> ou <c>scheduled</c>.</summary>
    [JsonPropertyName("result")]
    public string Result { get; set; } = string.Empty;

    [JsonPropertyName("payment")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PaymentDetailInfo? Payment { get; set; }

    [JsonPropertyName("overview")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlanOverview? Overview { get; set; }

    /// <summary><c>true</c>/<c>false</c> quando o responsável pediu para salvar o cartão; nulo quando não pediu.</summary>
    [JsonPropertyName("cardSaved")]
    public bool? CardSaved { get; set; }

    [JsonPropertyName("cardSavedMessage")]
    public string? CardSavedMessage { get; set; }
}
