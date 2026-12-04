namespace Pontua.Infra.Interfaces.AppServices;

/// <summary>
/// Falha ao entregar um email (007, R-03). <see cref="ErrorCode"/> é uma categoria curta e sem dados pessoais
/// (ex.: <c>http_429</c>, <c>http_422</c>, <c>timeout</c>, <c>all_suppressed</c>) — é o que vai para
/// <c>email_messages.last_error</c> e para o log.
/// </summary>
public class EmailDeliveryException : Exception
{
    public EmailDeliveryException(string errorCode, bool isTransient, int? retryAfterSeconds = null, Exception? inner = null)
        : base($"Falha ao enviar email ({errorCode}).", inner)
    {
        ErrorCode = errorCode;
        IsTransient = isTransient;
        RetryAfterSeconds = retryAfterSeconds;
    }

    public string ErrorCode { get; }

    /// <summary>Vale tentar de novo (timeout, 408, 429, 5xx).</summary>
    public bool IsTransient { get; }

    public int? RetryAfterSeconds { get; }
}
