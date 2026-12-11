using System.Text.Json.Serialization;
using Pontua.DTO.Billing;

namespace Pontua.DTO.Plans;

/// <summary>
/// <c>PUT /api/companies/{companyId}/plan/payment-method</c> (005, FR-004; 008 contracts/api.md): o corpo é o bloco de
/// pagamento (<see cref="PaymentInsertInfo"/>) — com <c>creditCard</c> troca o cartão das renovações. O campo
/// <c>paymentMethod</c> da 005 continua aceito como atalho de <c>method</c> durante a transição do app.
/// </summary>
public class PaymentMethodInsertInfo : PaymentInsertInfo
{
    /// <summary>(005, legado) <c>pix</c>, <c>boleto</c> ou <c>creditCard</c>; vale quando <c>method</c> não vem.</summary>
    [JsonPropertyName("paymentMethod")]
    public string? PaymentMethod { get; set; }

    /// <summary>Meio efetivo: <c>method</c> ou, sem ele, o atalho <see cref="PaymentMethod"/>.</summary>
    [JsonIgnore]
    public string? EffectiveMethod => !string.IsNullOrWhiteSpace(Method) ? Method : PaymentMethod;

    public override string ToString() => "***";
}
