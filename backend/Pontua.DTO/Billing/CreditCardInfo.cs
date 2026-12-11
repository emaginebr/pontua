using System.Text.Json.Serialization;

namespace Pontua.DTO.Billing;

/// <summary>
/// Cartão digitado no Pontua (008, R-01/R-09). Passa pela API só na requisição: nunca gravado, logado ou devolvido.
/// <see cref="ToString"/> devolve <c>***</c> para que nada vaze por log ou mensagem.
/// </summary>
public class CreditCardInfo
{
    [JsonPropertyName("holderName")]
    public string? HolderName { get; set; }

    [JsonPropertyName("number")]
    public string? Number { get; set; }

    /// <summary>1–12 (com ou sem zero à esquerda).</summary>
    [JsonPropertyName("expiryMonth")]
    public string? ExpiryMonth { get; set; }

    /// <summary>2 ou 4 dígitos.</summary>
    [JsonPropertyName("expiryYear")]
    public string? ExpiryYear { get; set; }

    [JsonPropertyName("ccv")]
    public string? Ccv { get; set; }

    public override string ToString() => "***";
}

/// <summary>Titular do cartão (008). Dados pessoais: nunca logados. <see cref="ToString"/> devolve <c>***</c>.</summary>
public class CreditCardHolderInfo
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("email")]
    public string? Email { get; set; }

    [JsonPropertyName("cpfCnpj")]
    public string? CpfCnpj { get; set; }

    /// <summary>CEP, 8 dígitos.</summary>
    [JsonPropertyName("postalCode")]
    public string? PostalCode { get; set; }

    [JsonPropertyName("addressNumber")]
    public string? AddressNumber { get; set; }

    [JsonPropertyName("addressComplement")]
    public string? AddressComplement { get; set; }

    /// <summary>10–11 dígitos (DDD + número).</summary>
    [JsonPropertyName("phone")]
    public string? Phone { get; set; }

    public override string ToString() => "***";
}
