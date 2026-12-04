namespace Pontua.Infra.Interfaces.AppServices;

/// <summary>
/// Acorda o dispatcher do outbox (007, R-03) logo depois do commit que enfileirou um email, para ele sair em segundos
/// sem esperar a próxima varredura. Sinais repetidos se fundem em um.
/// </summary>
public interface IEmailDispatchSignal
{
    void Notify();

    /// <summary>Espera um sinal ou o <paramref name="timeout"/>; devolve <c>true</c> se veio um sinal.</summary>
    Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken);
}
