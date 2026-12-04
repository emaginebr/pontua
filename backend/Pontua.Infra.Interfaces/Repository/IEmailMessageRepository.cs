namespace Pontua.Infra.Interfaces.Repository;

/// <summary>Outbox e registro de emails (<c>email_messages</c>, 007 R-03).</summary>
public interface IEmailMessageRepository<TModel> where TModel : class
{
    /// <summary>
    /// Insere na transação corrente. Com <c>DedupeKey</c> já existente não insere nada e devolve <c>false</c>
    /// (<c>ON CONFLICT DO NOTHING</c> — não aborta a transação).
    /// </summary>
    Task<bool> TryInsertAsync(TModel message);

    /// <summary>
    /// Reserva até <paramref name="batchSize"/> mensagens devidas — <c>Pending</c> com <c>next_attempt_at ≤ now</c> ou
    /// <c>Sending</c> com a reserva vencida (réplica caiu no meio) — num único <c>UPDATE … FOR UPDATE SKIP LOCKED</c>:
    /// passam a <c>Sending</c>, <c>attempts + 1</c> e <c>next_attempt_at = leaseUntil</c>. Réplicas concorrentes nunca
    /// recebem a mesma mensagem.
    /// </summary>
    Task<List<TModel>> ClaimDueAsync(DateTime now, DateTime leaseUntil, int batchSize, CancellationToken cancellationToken = default);

    /// <summary><c>Sending</c> → <c>Sent</c>.</summary>
    Task MarkSentAsync(long emailMessageId, string? providerMessageId, DateTime sentAt, CancellationToken cancellationToken = default);

    /// <summary><c>Sending</c> → <c>Pending</c> com nova tentativa em <paramref name="nextAttemptAt"/>.</summary>
    Task MarkRetryAsync(long emailMessageId, DateTime nextAttemptAt, string error, CancellationToken cancellationToken = default);

    /// <summary><c>Sending</c> → <c>Failed</c>.</summary>
    Task MarkFailedAsync(long emailMessageId, string error, CancellationToken cancellationToken = default);

    Task<TModel?> GetByIdAsync(long emailMessageId);

    Task<bool> ExistsDedupeKeyAsync(string dedupeKey);
}
