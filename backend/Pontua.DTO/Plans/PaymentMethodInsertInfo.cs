using System.Text.Json.Serialization;

namespace Pontua.DTO.Plans;

/// <summary><c>PUT /api/companies/{companyId}/plan/payment-method</c> (005, FR-004): meio das próximas renovações.</summary>
public class PaymentMethodInsertInfo
{
    /// <summary><c>pix</c>, <c>boleto</c> ou <c>creditCard</c>.</summary>
    [JsonPropertyName("paymentMethod")]
    public string? PaymentMethod { get; set; }
}
