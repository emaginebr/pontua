using Pontua.Domain.Exceptions;
using Pontua.Infra.Interfaces.AppServices;

namespace Pontua.Domain.Services;

/// <summary>Tradução das falhas da porta de pagamento para as exceções de domínio (005, T011).</summary>
public static class GatewayErrors
{
    /// <summary>
    /// Indisponível (inclui pagamento desligado) → <see cref="PaymentUnavailableException"/> (503); recusa do pagador →
    /// <see cref="PayerInvalidException"/> (400, mensagem fixa — nunca a do provedor, 008 FR-016), no campo quando conhecido.
    /// </summary>
    public static DomainException Translate(PaymentGatewayFailureException failure) => failure.Kind switch
    {
        PaymentGatewayFailureKind.Rejected => new PayerInvalidException(failure.Field),
        _ => new PaymentUnavailableException()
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
