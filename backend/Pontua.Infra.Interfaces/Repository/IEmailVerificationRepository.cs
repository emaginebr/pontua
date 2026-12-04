namespace Pontua.Infra.Interfaces.Repository;

/// <summary>Códigos de verificação de email (<c>email_verifications</c>, 007 R-05). Só o HMAC do código é guardado.</summary>
public interface IEmailVerificationRepository<TModel> where TModel : class
{
    Task<TModel> InsertAsync(TModel verification);
    Task<TModel> UpdateAsync(TModel verification);

    /// <summary>Código mais recente do usuário que não foi consumido nem substituído (rastreado), ou nulo.</summary>
    Task<TModel?> GetCurrentAsync(long userId);

    /// <summary>Código mais recente do usuário (qualquer estado), sem rastreamento — base do "reenvio ≥ 60 s".</summary>
    Task<TModel?> GetLatestAsync(long userId);

    /// <summary>Códigos gerados para o usuário desde <paramref name="since"/> — base do "≤ 5 por hora".</summary>
    Task<int> CountSinceAsync(long userId, DateTime since);

    /// <summary>Criação do código mais antigo desde <paramref name="since"/> (quando o limite por hora libera de novo).</summary>
    Task<DateTime?> GetOldestCreatedSinceAsync(long userId, DateTime since);

    /// <summary>Marca <c>superseded_at</c> nos códigos ainda não consumidos nem substituídos do usuário.</summary>
    Task<int> SupersedeOpenAsync(long userId, DateTime now);
}
