namespace Pontua.Infra.Interfaces.AppServices;

/// <summary>
/// Versão de sessão do usuário (007, R-06; claim <c>sv</c> do JWT) com cache em memória de 60 s por usuário, para a
/// validação do token não consultar o banco a cada requisição. Quem incrementa a versão chama
/// <see cref="Invalidate"/> (vale nesta réplica na hora; nas demais, em até 60 s).
/// </summary>
public interface ISessionVersionStore
{
    /// <summary>Versão atual; nula se o usuário não existe.</summary>
    Task<int?> GetAsync(long userId, CancellationToken cancellationToken = default);

    void Invalidate(long userId);
}
