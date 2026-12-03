namespace Pontua.Infra.Interfaces.AppServices;

/// <summary>Tipo da falha da porta de pagamento.</summary>
public enum PaymentGatewayFailureKind
{
    /// <summary>Provedor fora do ar, timeout, 429/5xx ou configuração recusada (401/403) → 503 no Pontua.</summary>
    Unavailable = 0,

    /// <summary>O provedor recusou os dados (400) → 400 com o campo, quando conhecido.</summary>
    Rejected = 1
}

/// <summary>
/// Falha da porta de pagamento (R-02), independente do provedor. A mensagem é exibível e não contém chave, token nem
/// CPF/CNPJ; o domínio a traduz para <c>PaymentGatewayException</c> (503) ou <c>ValidationException</c> (400).
/// </summary>
public class PaymentGatewayFailureException : Exception
{
    public PaymentGatewayFailureException(PaymentGatewayFailureKind kind, string message, string? field = null, Exception? inner = null)
        : base(message, inner)
    {
        Kind = kind;
        Field = field;
    }

    public PaymentGatewayFailureKind Kind { get; }

    /// <summary>Campo do Pontua a que a recusa se refere (<c>cpfCnpj</c>, <c>email</c>…), quando conhecido.</summary>
    public string? Field { get; }
}
