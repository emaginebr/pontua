using System.Net;

namespace Pontua.DTO.Asaas;

/// <summary>
/// Falha numa chamada ao Asaas (skill dotnet-asaas). A mensagem nunca contém chave, token, dados pessoais nem a descrição
/// do erro devolvida pelo Asaas (008, FR-016): só status e códigos.
/// </summary>
public class AsaasException : Exception
{
    public AsaasException(string message, HttpStatusCode? statusCode = null,
        IReadOnlyList<string>? errorCodes = null, Exception? inner = null)
        : base(message, inner)
    {
        StatusCode = statusCode;
        ErrorCodes = errorCodes ?? Array.Empty<string>();
    }

    public HttpStatusCode? StatusCode { get; }

    /// <summary>Códigos do Asaas (ex.: <c>invalid_cpfCnpj</c>, <c>invalid_creditCard</c>). Podem ir ao log.</summary>
    public IReadOnlyList<string> ErrorCodes { get; }

    /// <summary>Rede, timeout, 429 e 5xx: vale tentar de novo.</summary>
    public bool IsTransient => StatusCode is null || StatusCode == (HttpStatusCode)429 || (int)StatusCode >= 500;

    /// <summary>401/403: chave errada, chave de outro ambiente ou sem permissão — erro de implantação.</summary>
    public bool IsMisconfigured => StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden;

    /// <summary>400 do Asaas (dados recusados): nunca reenviar automaticamente.</summary>
    public bool IsBadRequest => StatusCode == HttpStatusCode.BadRequest;

    /// <summary>
    /// 400 com <c>invalid_creditCard</c>: o cartão foi recusado (recusa da operadora/emissor), diferente de outros 400
    /// (dados inválidos) — 008, R-01.
    /// </summary>
    public bool IsCardRefusal =>
        IsBadRequest && ErrorCodes.Any(c => string.Equals(c, AsaasErrorCodes.INVALID_CREDIT_CARD, StringComparison.OrdinalIgnoreCase));
}
