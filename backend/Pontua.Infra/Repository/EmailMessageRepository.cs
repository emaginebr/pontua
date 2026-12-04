using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Pontua.Domain.Enums;
using Pontua.Domain.Models;
using Pontua.Infra.Context;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Infra.Repository;

/// <summary>
/// Outbox de emails (007, R-03). A inserção usa <c>ON CONFLICT (dedupe_key) DO NOTHING</c> para não abortar a transação
/// da regra de negócio com um duplicado; a reserva do dispatcher é um único <c>UPDATE … WHERE id IN (SELECT … FOR UPDATE
/// SKIP LOCKED)</c>, seguro com várias réplicas.
/// </summary>
public class EmailMessageRepository : IEmailMessageRepository<EmailMessage>
{
    private readonly PontuaContext _context;

    public EmailMessageRepository(PontuaContext context)
    {
        _context = context;
    }

    public async Task<bool> TryInsertAsync(EmailMessage message)
    {
        // Instantes como parâmetros tipados "timestamp without time zone" (UTC por convenção, Princípio V): o EF mapearia
        // DateTime para timestamptz em SQL cru.
        var ids = await _context.Database.SqlQuery<long>($"""
            INSERT INTO email_messages
                (type, to_email, to_name, payload, status, attempts, next_attempt_at, provider_message_id, last_error,
                 company_id, user_id, dedupe_key, created_at, sent_at)
            VALUES
                ({(int)message.Type}, {message.ToEmail}, {message.ToName}, CAST({message.Payload} AS jsonb), {(int)message.Status},
                 {message.Attempts}, {Ts("next_attempt_at", message.NextAttemptAt)}, {message.ProviderMessageId}, {message.LastError},
                 {message.CompanyId}, {message.UserId}, {message.DedupeKey}, {Ts("created_at", message.CreatedAt)}, {Ts("sent_at", message.SentAt)})
            ON CONFLICT (dedupe_key) DO NOTHING
            RETURNING email_message_id AS "Value"
            """).ToListAsync();

        if (ids.Count == 0)
            return false;
        message.EmailMessageId = ids[0];
        return true;
    }

    public async Task<List<EmailMessage>> ClaimDueAsync(DateTime now, DateTime leaseUntil, int batchSize,
        CancellationToken cancellationToken = default)
    {
        // ToListAsync não compõe o SQL (o UPDATE … RETURNING não pode virar subconsulta).
        return await _context.EmailMessages.FromSql($"""
            UPDATE email_messages
               SET status = {(int)EmailStatus.Sending}, attempts = attempts + 1, next_attempt_at = {Ts("lease_until", leaseUntil)}
             WHERE email_message_id IN (
                   SELECT email_message_id
                     FROM email_messages
                    WHERE status IN ({(int)EmailStatus.Pending}, {(int)EmailStatus.Sending})
                      AND next_attempt_at <= {Ts("now", now)}
                    ORDER BY next_attempt_at
                    LIMIT {batchSize}
                      FOR UPDATE SKIP LOCKED)
            RETURNING *
            """).AsNoTracking().ToListAsync(cancellationToken);
    }

    public Task MarkSentAsync(long emailMessageId, string? providerMessageId, DateTime sentAt,
        CancellationToken cancellationToken = default) =>
        _context.EmailMessages
            .Where(m => m.EmailMessageId == emailMessageId && m.Status == EmailStatus.Sending)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.Status, EmailStatus.Sent)
                .SetProperty(m => m.ProviderMessageId, providerMessageId)
                .SetProperty(m => m.SentAt, sentAt)
                .SetProperty(m => m.LastError, (string?)null), cancellationToken);

    public Task MarkRetryAsync(long emailMessageId, DateTime nextAttemptAt, string error,
        CancellationToken cancellationToken = default) =>
        _context.EmailMessages
            .Where(m => m.EmailMessageId == emailMessageId && m.Status == EmailStatus.Sending)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.Status, EmailStatus.Pending)
                .SetProperty(m => m.NextAttemptAt, nextAttemptAt)
                .SetProperty(m => m.LastError, Truncate(error)), cancellationToken);

    public Task MarkFailedAsync(long emailMessageId, string error, CancellationToken cancellationToken = default) =>
        _context.EmailMessages
            .Where(m => m.EmailMessageId == emailMessageId && m.Status == EmailStatus.Sending)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.Status, EmailStatus.Failed)
                .SetProperty(m => m.LastError, Truncate(error)), cancellationToken);

    public Task<EmailMessage?> GetByIdAsync(long emailMessageId) =>
        _context.EmailMessages.AsNoTracking().FirstOrDefaultAsync(m => m.EmailMessageId == emailMessageId);

    public Task<bool> ExistsDedupeKeyAsync(string dedupeKey) =>
        _context.EmailMessages.AnyAsync(m => m.DedupeKey == dedupeKey);

    /// <summary>Parâmetro <c>timestamp without time zone</c> com o instante UTC (nome único por comando).</summary>
    private static NpgsqlParameter Ts(string name, DateTime? value) =>
        new("@ts_" + name, NpgsqlDbType.Timestamp)
        {
            Value = value.HasValue
                ? DateTime.SpecifyKind(value.Value.Kind == DateTimeKind.Local ? value.Value.ToUniversalTime() : value.Value, DateTimeKind.Unspecified)
                : DBNull.Value
        };

    private static string Truncate(string value) => value.Length <= 300 ? value : value[..300];
}
