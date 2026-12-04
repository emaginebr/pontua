namespace Pontua.Infra.Interfaces.Repository;

/// <summary>Pedidos de redefinição de senha (<c>password_resets</c>, 007 R-06). Só o SHA-256 do token é guardado.</summary>
public interface IPasswordResetRepository<TModel> where TModel : class
{
    Task<TModel> InsertAsync(TModel reset);
    Task<TModel> UpdateAsync(TModel reset);

    /// <summary>Pedido pelo hash do token (rastreado), em qualquer estado, ou nulo.</summary>
    Task<TModel?> GetByTokenHashAsync(string tokenHash);

    /// <summary>Pedidos do usuário desde <paramref name="since"/> — base do "≤ 5 por email/hora".</summary>
    Task<int> CountSinceAsync(long userId, DateTime since);

    /// <summary>
    /// Marca <c>used_at</c> num único <c>UPDATE</c> condicional (ainda utilizável em <paramref name="now"/>). <c>false</c> =
    /// outro pedido usou/substituiu o token antes — dois resets simultâneos com o mesmo link não passam os dois.
    /// </summary>
    Task<bool> TryMarkUsedAsync(long passwordResetId, DateTime now);

    /// <summary>Marca <c>superseded_at</c> nos pedidos ainda não usados nem substituídos do usuário.</summary>
    Task<int> SupersedeOpenAsync(long userId, DateTime now);
}
