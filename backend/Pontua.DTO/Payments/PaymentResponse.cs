namespace Pontua.DTO.Payments;

/// <summary>Resposta do gateway de pagamento.</summary>
public class PaymentResponse
{
    public bool Approved { get; set; }

    /// <summary>Referência da transação no gateway (simulado: <c>sim-{guid}</c>).</summary>
    public string? Reference { get; set; }

    public string? Message { get; set; }
}
