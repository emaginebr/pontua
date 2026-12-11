using System.Text.Json.Serialization;

namespace Pontua.DTO.Billing;

/// <summary>Bandeira e final de um cartão (exibido como "Visa •••• 4242"). Nunca número completo, validade ou token.</summary>
public class CardInfo
{
    /// <summary>Bandeira em maiúsculas (ex.: <c>VISA</c>).</summary>
    [JsonPropertyName("brand")]
    public string Brand { get; set; } = string.Empty;

    [JsonPropertyName("last4")]
    public string Last4 { get; set; } = string.Empty;

    /// <summary>Monta a partir de bandeira/final gravados; nulo se faltar algum.</summary>
    public static CardInfo? From(string? brand, string? last4) =>
        string.IsNullOrWhiteSpace(brand) || string.IsNullOrWhiteSpace(last4)
            ? null
            : new CardInfo { Brand = brand.Trim(), Last4 = last4.Trim() };
}
