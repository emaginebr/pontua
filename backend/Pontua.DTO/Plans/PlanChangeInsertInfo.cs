using System.Text.Json.Serialization;
using Pontua.DTO.Billing;

namespace Pontua.DTO.Plans;

/// <summary><c>POST /api/companies/{companyId}/plan/change</c>.</summary>
public class PlanChangeInsertInfo
{
    /// <summary><c>free</c>, <c>team</c>, <c>business</c> ou <c>unlimited</c>.</summary>
    [JsonPropertyName("plan")]
    public string? Plan { get; set; }

    /// <summary><c>monthly</c> ou <c>yearly</c>; obrigatório salvo para <c>free</c> (ignorado nele).</summary>
    [JsonPropertyName("billingPeriod")]
    public string? BillingPeriod { get; set; }

    /// <summary>
    /// <c>pix</c>, <c>boleto</c> ou <c>creditCard</c> (005): obrigatório quando a troca vale já com o provedor real
    /// (contratação, upgrade, mensal → anual); ignorado no agendamento e no Grátis. No simulado, padrão <c>pix</c>.
    /// </summary>
    [JsonPropertyName("paymentMethod")]
    public string? PaymentMethod { get; set; }

    /// <summary>
    /// Bloco de pagamento (008): obrigatório para cartão; <see cref="PaymentMethod"/> continua aceito como atalho de
    /// <c>payment.method</c> para PIX/boleto durante a transição do app.
    /// </summary>
    [JsonPropertyName("payment")]
    public PaymentInsertInfo? Payment { get; set; }

    /// <summary>Meio efetivo: <c>payment.method</c> ou, sem ele, o atalho <see cref="PaymentMethod"/>.</summary>
    [JsonIgnore]
    public string? EffectiveMethod => !string.IsNullOrWhiteSpace(Payment?.Method) ? Payment!.Method : PaymentMethod;

    /// <summary>Nunca expõe os dados do cartão.</summary>
    public override string ToString() => $"{Plan}/{BillingPeriod}";
}
