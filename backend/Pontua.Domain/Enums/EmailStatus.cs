namespace Pontua.Domain.Enums;

/// <summary>Situação de uma mensagem do outbox (007, data-model.md › Transições).</summary>
public enum EmailStatus
{
    Pending = 1,
    Sending = 2,
    Sent = 3,
    Failed = 4
}
