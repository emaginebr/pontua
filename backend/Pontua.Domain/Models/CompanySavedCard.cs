namespace Pontua.Domain.Models;

/// <summary>
/// Cartão salvo da empresa (008, R-10), no máximo um por empresa (salvar outro substitui). Guarda só o token cifrado
/// (AES-256-GCM), a bandeira e o final — nunca número, validade ou CVV. O token só vale com o cliente que o gerou
/// (<see cref="ProviderCustomerId"/>).
/// </summary>
public class CompanySavedCard
{
    public long CompanySavedCardId { get; set; }
    public long CompanyId { get; set; }

    /// <summary>Cliente no provedor que gerou o token.</summary>
    public string ProviderCustomerId { get; set; } = string.Empty;

    /// <summary><c>base64(nonce|tag|cifra)</c>; nunca devolvido nem logado.</summary>
    public string TokenEncrypted { get; set; } = string.Empty;

    /// <summary>Bandeira em maiúsculas (ex.: <c>VISA</c>).</summary>
    public string Brand { get; set; } = string.Empty;

    /// <summary>Últimos 4 dígitos.</summary>
    public string Last4 { get; set; } = string.Empty;

    public long? SavedByUserId { get; set; }

    /// <summary>Cobrança que salvou o cartão.</summary>
    public long? SourcePaymentId { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>Nunca expõe o token (nem cifrado) em logs ou mensagens.</summary>
    public override string ToString() => $"{Brand} •••• {Last4}";
}
