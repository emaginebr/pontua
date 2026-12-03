namespace Pontua.DTO.Payments;

/// <summary>Instruções de pagamento buscadas na hora (não gravadas: o QR do PIX expira).</summary>
public class GatewayPaymentInstructions
{
    public GatewayPixInstructions? Pix { get; set; }
    public GatewayBoletoInstructions? Boleto { get; set; }
}

public class GatewayPixInstructions
{
    /// <summary>PIX copia e cola.</summary>
    public string Payload { get; set; } = string.Empty;

    /// <summary><c>data:image/png;base64,…</c>.</summary>
    public string? QrCodeImage { get; set; }

    /// <summary>Validade do QR (horário de Brasília, sem fuso).</summary>
    public DateTime? ExpiresAt { get; set; }
}

public class GatewayBoletoInstructions
{
    /// <summary>Linha digitável.</summary>
    public string IdentificationField { get; set; } = string.Empty;

    /// <summary>PDF do boleto.</summary>
    public string? BankSlipUrl { get; set; }
}
