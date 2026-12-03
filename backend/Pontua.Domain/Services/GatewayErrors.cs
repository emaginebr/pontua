using Pontua.Domain.Exceptions;
using Pontua.Infra.Interfaces.AppServices;

namespace Pontua.Domain.Services;

/// <summary>Tradução das falhas da porta de pagamento para as exceções de domínio (005, T011).</summary>
public static class GatewayErrors
{
    /// <summary>
    /// Indisponível → <see cref="PaymentGatewayException"/> (503); recusa com campo → <see cref="ValidationException"/>
    /// no campo (400, ex.: <c>cpfCnpj</c>); recusa sem campo → <see cref="ValidationException"/> geral.
    /// </summary>
    public static DomainException Translate(PaymentGatewayFailureException failure) => failure.Kind switch
    {
        PaymentGatewayFailureKind.Rejected when !string.IsNullOrWhiteSpace(failure.Field)
            => new ValidationException(failure.Field!, failure.Message),
        PaymentGatewayFailureKind.Rejected => new ValidationException(failure.Message),
        _ => new PaymentGatewayException()
    };

    /// <summary>Executa uma chamada à porta traduzindo a falha.</summary>
    public static async Task<T> CallAsync<T>(Func<Task<T>> call)
    {
        try
        {
            return await call();
        }
        catch (PaymentGatewayFailureException failure)
        {
            throw Translate(failure);
        }
    }

    public static async Task CallAsync(Func<Task> call)
    {
        try
        {
            await call();
        }
        catch (PaymentGatewayFailureException failure)
        {
            throw Translate(failure);
        }
    }
}
