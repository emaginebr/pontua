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

    /// <summary>
    /// Só na resposta do <c>PUT billing-profile</c> (008, R-10): <c>true</c> quando a troca do CPF/CNPJ apagou o cartão
    /// salvo da empresa. Nulo (omitido) no <c>GET</c>.
    /// </summary>
    [JsonPropertyName("savedCardRemoved")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? SavedCardRemoved { get; set; }
}
