using System.Text.Json.Serialization;

namespace Pontua.DTO.Billing;

/// <summary>Dados de cobrança da empresa. CPF/CNPJ sempre mascarado (FR-024).</summary>
public class BillingProfileInfo
{
    public const string PERSON_INDIVIDUAL = "individual";
    public const string PERSON_COMPANY = "company";

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary><c>***.456.789-**</c> ou <c>12.***.***/0001-**</c>.</summary>
    [JsonPropertyName("cpfCnpjMasked")]
    public string CpfCnpjMasked { get; set; } = string.Empty;

    /// <summary><c>individual</c> (CPF) ou <c>company</c> (CNPJ).</summary>
    [JsonPropertyName("personType")]
    public string PersonType { get; set; } = PERSON_INDIVIDUAL;

    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    /// <summary>Data da última alteração no fuso da empresa.</summary>
    [JsonPropertyName("updatedAt")]
    public DateOnly UpdatedAt { get; set; }
}
