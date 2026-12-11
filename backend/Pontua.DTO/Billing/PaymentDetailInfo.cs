using System.Text.Json.Serialization;

namespace Pontua.DTO.Billing;

/// <summary>
/// <c>GET payments/{paymentId}</c>: a cobrança com as instruções de pagamento. <c>pix</c>/<c>boleto</c> só vêm para
/// cobranças <c>pending</c>/<c>overdue</c> do meio correspondente. O PDF do boleto sai pela própria API (<c>pdfUrl</c>).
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
    [JsonPropertyName("copyPaste")]
    public string CopyPaste { get; set; } = string.Empty;

    /// <summary><c>data:image/png;base64,…</c>.</summary>
    [JsonPropertyName("qrCodeImage")]
    public string? QrCodeImage { get; set; }

    /// <summary>Validade do QR (horário de Brasília).</summary>
    [JsonPropertyName("expiresAt")]
    public DateTime? ExpiresAt { get; set; }
}

public class BoletoInstructionsInfo
{
    /// <summary>Linha digitável.</summary>
    [JsonPropertyName("digitableLine")]
    public string DigitableLine { get; set; } = string.Empty;

    /// <summary>Rota da própria API que devolve o PDF (<c>/api/companies/{companyId}/payments/{paymentId}/boleto.pdf</c>).</summary>
    [JsonPropertyName("pdfUrl")]
    public string? PdfUrl { get; set; }

    /// <summary>Rota relativa do PDF do boleto na API do Pontua.</summary>
    public static string PdfRoute(long companyId, long paymentId) =>
        $"/api/companies/{companyId}/payments/{paymentId}/boleto.pdf";
}
