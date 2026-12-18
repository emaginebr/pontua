namespace Pontua.Domain.Enums;

/// <summary>
/// Situação da justificativa de um dia (012, data-model.md › Estados). Só <c>Pending</c> e <c>Approved</c> estão
/// ativas (no máximo uma por membro e dia); <c>Rejected</c> e <c>Cancelled</c> ficam no histórico sem efeito.
/// </summary>
public enum JustificationStatus
{
    Pending = 1,
    Approved = 2,
    Rejected = 3,
    Cancelled = 4
}

public static class JustificationStatusExtensions
{
    /// <summary>Aguardando ou aprovada: ocupa o dia (índice único parcial) e tem efeito na avaliação.</summary>
    public static bool IsActive(this JustificationStatus status) =>
        status is JustificationStatus.Pending or JustificationStatus.Approved;
}
