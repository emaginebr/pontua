using System.Text.Json.Serialization;

namespace Pontua.DTO.Billing;

/// <summary>
/// Bloco de pagamento (008, contracts/api.md › <c>PaymentInsertInfo</c>) usado em <c>POST plan/change</c>,
/// <c>POST payments/{id}/pay</c> e <c>PUT plan/payment-method</c>. Com <c>creditCard</c>: cartão digitado
/// (<see cref="CreditCard"/> + <see cref="CreditCardHolder"/>, opcionalmente <see cref="SaveCard"/>) ou o cartão salvo
/// (<see cref="UseSavedCard"/>). <see cref="ToString"/> devolve <c>***</c>.
/// </summary>
public class PaymentInsertInfo
{
    public const string METHOD_PIX = "pix";
    public const string METHOD_BOLETO = "boleto";
    public const string METHOD_CREDIT_CARD = "creditCard";

    /// <summary><c>pix</c>, <c>boleto</c> ou <c>creditCard</c>.</summary>
    [JsonPropertyName("method")]
    public string? Method { get; set; }

    [JsonPropertyName("creditCard")]
    public CreditCardInfo? CreditCard { get; set; }

    [JsonPropertyName("creditCardHolder")]
    public CreditCardHolderInfo? CreditCardHolder { get; set; }

    /// <summary>Salvar este cartão para as próximas compras (consentimento explícito; padrão falso).</summary>
    [JsonPropertyName("saveCard")]
    public bool SaveCard { get; set; }

    /// <summary>Pagar com o cartão salvo da empresa (sem CVV).</summary>
    [JsonPropertyName("useSavedCard")]
    public bool UseSavedCard { get; set; }

    /// <summary>É pagamento com cartão de crédito.</summary>
    [JsonIgnore]
    public bool IsCreditCard => string.Equals(Method?.Trim(), METHOD_CREDIT_CARD, StringComparison.OrdinalIgnoreCase);

    public override string ToString() => "***";
}
