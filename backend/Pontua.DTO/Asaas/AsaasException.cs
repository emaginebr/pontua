using System.Net;

namespace Pontua.DTO.Asaas;

/// <summary>Falha numa chamada ao Asaas (skill dotnet-asaas). A mensagem nunca contém chave, token ou dados pessoais.</summary>
public class AsaasException : Exception
{
    public AsaasException(string message, HttpStatusCode? statusCode = null,
        IReadOnlyList<string>? errorCodes = null, Exception? inner = null, string? description = null)
        : base(message, inner)
    {
        StatusCode = statusCode;
        ErrorCodes = errorCodes ?? Array.Empty<string>();
        Description = description;
    }

    public HttpStatusCode? StatusCode { get; }

    /// <summary>Códigos do Asaas (ex.: <c>invalid_cpfCnpj</c>). Podem ir ao log.</summary>
    public IReadOnlyList<string> ErrorCodes { get; }

    /// <summary>Descrição do 1º erro de um 400, exibível ao usuário; pode ecoar dados pessoais — não logar.</summary>
    public string? Description { get; }

    /// <summary>Rede, timeout, 429 e 5xx: vale tentar de novo.</summary>
    public bool IsTransient => StatusCode is null || StatusCode == (HttpStatusCode)429 || (int)StatusCode >= 500;

    /// <summary>401/403: chave errada, chave de outro ambiente ou sem permissão — erro de implantação.</summary>
    public bool IsMisconfigured => StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden;
}
