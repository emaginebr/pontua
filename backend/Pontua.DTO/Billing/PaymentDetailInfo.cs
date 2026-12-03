using System.Text.Json.Serialization;

namespace Pontua.DTO.Billing;

/// <summary>
/// <c>GET payments/{paymentId}</c>: a cobrança com as instruções de pagamento. <c>pix</c>/<c>boleto</c> só vêm para
/// cobranças <c>pending</c>/<c>overdue</c> do meio correspondente; cartão usa <c>invoiceUrl</c>.
/// </summary>
public class PaymentDetailInfo : PaymentInfo
{
    [JsonPropertyName("pix")]
    public PixInstructionsInfo? Pix { get; set; }

    [JsonPropertyName("boleto")]
    public BoletoInstructionsInfo? Boleto { get; set; }
}

public class PixInstructionsInfo
{
    /// <summary>PIX copia e cola (alternativa ao QR).</summary>
    [JsonPropertyName("payload")]
    public string Payload { get; set; } = string.Empty;

    /// <summary><c>data:image/png;base64,…</c>.</summary>
    [JsonPropertyName("qrCodeImage")]
    public string? QrCodeImage { get; set; }

    /// <summary>Validade do QR (horário de Brasília).</summary>
    [JsonPropertyName("expiresAt")]
    public DateTime? ExpiresAt { get; set; }
}

public class BoletoInstructionsInfo
{
    [JsonPropertyName("identificationField")]
    public string IdentificationField { get; set; } = string.Empty;

    [JsonPropertyName("bankSlipUrl")]
    public string? BankSlipUrl { get; set; }
}
