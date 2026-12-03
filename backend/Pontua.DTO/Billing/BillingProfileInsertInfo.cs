using System.Text.Json.Serialization;

namespace Pontua.DTO.Billing;

/// <summary><c>PUT /api/companies/{companyId}/billing-profile</c> (FR-001).</summary>
public class BillingProfileInsertInfo
{
    /// <summary>Nome ou razão social (2–120).</summary>
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    /// <summary>CPF (11) ou CNPJ (14), com ou sem máscara.</summary>
    [JsonPropertyName("cpfCnpj")]
    public string? CpfCnpj { get; set; }

    /// <summary>E-mail de cobrança (o Asaas envia as cobranças para ele).</summary>
    [JsonPropertyName("email")]
    public string? Email { get; set; }
}
