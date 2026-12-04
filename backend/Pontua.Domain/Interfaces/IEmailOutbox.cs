using Pontua.Domain.Enums;

namespace Pontua.Domain.Interfaces;

/// <summary>
/// Saída de emails transacionais (007, R-03).
/// <list type="bullet">
/// <item><see cref="EnqueueAsync"/>: emails de evento (boas-vindas, convite, plano, senha alterada) entram no outbox
/// na transação corrente — atômicos com a regra de negócio — e o dispatcher é acordado depois do commit.</item>
/// <item><see cref="SendNowAsync"/>: emails com segredo (código, redefinição) são renderizados e enviados na hora, com
/// até 3 tentativas rápidas; o segredo nunca é gravado (a linha em <c>email_messages</c> fica sem payload). Chame
/// depois do commit.</item>
/// </list>
/// </summary>
public interface IEmailOutbox
{
    /// <summary>
    /// Enfileira. <paramref name="values"/> são os valores do template (texto puro, sem segredo nem CPF/CNPJ).
    /// Devolve <c>false</c> se <paramref name="dedupeKey"/> já foi usado (nada é inserido). Tipo com segredo →
    /// <see cref="InvalidOperationException"/>.
    /// </summary>
    Task<bool> EnqueueAsync(EmailType type, string toEmail, string? toName, IReadOnlyDictionary<string, string> values,
        string? dedupeKey = null, long? companyId = null, long? userId = null);

    /// <summary>Renderiza e envia agora (até 3 tentativas); registra o resultado sem payload. Nunca lança por falha de envio.</summary>
    Task<EmailSendOutcome> SendNowAsync(EmailType type, string toEmail, string? toName, IReadOnlyDictionary<string, string> values,
        long? companyId = null, long? userId = null, CancellationToken cancellationToken = default);
}

/// <summary>Resultado de <see cref="IEmailOutbox.SendNowAsync"/>; <see cref="ErrorCode"/> é uma categoria sem dados pessoais.</summary>
public sealed record EmailSendOutcome(bool Sent, string? ErrorCode = null)
{
    public static readonly EmailSendOutcome Success = new(true);
}
