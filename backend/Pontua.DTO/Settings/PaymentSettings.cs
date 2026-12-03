namespace Pontua.DTO.Settings;

/// <summary>
/// Seção <c>Payment</c> (variável <c>Payment__SimulatedResult</c>). O pagamento é simulado em todos os ambientes
/// (FR-023): <c>approve</c> (padrão) aprova toda cobrança; <c>decline</c> recusa, para testar o fluxo de falha.
/// </summary>
public class PaymentSettings
{
    public const string SECTION = "Payment";
    public const string APPROVE = "approve";
    public const string DECLINE = "decline";

    public string SimulatedResult { get; set; } = APPROVE;

    /// <summary>A simulação está configurada para recusar.</summary>
    public bool Declines => string.Equals(SimulatedResult?.Trim(), DECLINE, StringComparison.OrdinalIgnoreCase);
}
