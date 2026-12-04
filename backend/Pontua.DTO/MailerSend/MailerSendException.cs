using System.Net;

namespace Pontua.DTO.MailerSend;

/// <summary>
/// Falha da MailerSend (skill dotnet-mailersend). A mensagem nunca traz o token, o destinatário nem o corpo do email.
/// <see cref="IsTransient"/>: sem resposta (timeout/rede), 408, 429 e 5xx — pode tentar de novo; 401/403/422 não.
/// </summary>
public class MailerSendException : Exception
{
    public MailerSendException(string message, HttpStatusCode? statusCode = null, int? retryAfterSeconds = null,
        IReadOnlyCollection<string>? errorFields = null, Exception? inner = null)
        : base(message, inner)
    {
        StatusCode = statusCode;
        RetryAfterSeconds = retryAfterSeconds;
        ErrorFields = errorFields ?? Array.Empty<string>();
    }

    public HttpStatusCode? StatusCode { get; }

    /// <summary>Segundos a esperar antes de tentar de novo (429).</summary>
    public int? RetryAfterSeconds { get; }

    /// <summary>Campos recusados no 422 (só os nomes; os textos podem citar o destinatário).</summary>
    public IReadOnlyCollection<string> ErrorFields { get; }

    public bool IsTransient =>
        StatusCode is null || StatusCode == HttpStatusCode.RequestTimeout || StatusCode == (HttpStatusCode)429 || (int)StatusCode >= 500;
}
