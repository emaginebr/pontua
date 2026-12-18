using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;

namespace Pontua.Domain.Models;

/// <summary>
/// Justificativa de um dia de trabalho de um membro (012, data-model.md): dispensa, feriado ou justificativa médica.
/// Criada por <see cref="Create"/> e alterada só pelas transições <see cref="Approve"/>, <see cref="Reject"/> e
/// <see cref="Cancel"/> (pending → approved | rejected | cancelled; approved → cancelled).
/// Sem intervalo vale para o dia inteiro; com <see cref="StartTime"/>/<see cref="EndTime"/> vale para parte do dia (013).
/// </summary>
public class DayJustification
{
    public const int NOTE_MAX_LENGTH = 500;
    public const string NOT_PENDING_MESSAGE = "Esta justificativa já foi decidida.";
    public const string NOT_ACTIVE_MESSAGE = "Esta justificativa já foi recusada ou removida.";
    public const string PARTIAL_BOTH_REQUIRED_MESSAGE = "Informe o início e o fim do horário justificado.";
    public const string PARTIAL_RANGE_MESSAGE = "O fim do horário justificado deve ser depois do início.";

    public long DayJustificationId { get; set; }
    public long CompanyId { get; private set; }
    public long MemberId { get; private set; }

    /// <summary>Dia local da empresa.</summary>
    public DateOnly WorkDate { get; private set; }

    public JustificationType Type { get; private set; }
    public string? Note { get; private set; }

    /// <summary>Início do intervalo justificado (013, horário local da empresa); nulo = dia inteiro.</summary>
    public TimeOnly? StartTime { get; private set; }

    /// <summary>Fim do intervalo justificado (013), sempre depois de <see cref="StartTime"/>; nulo = dia inteiro.</summary>
    public TimeOnly? EndTime { get; private set; }

    public JustificationStatus Status { get; private set; }
    public long CreatedByMemberId { get; private set; }
    public DateTime CreatedAt { get; private set; }

    /// <summary>Quem aprovou, recusou, cancelou ou removeu.</summary>
    public long? ReviewedByMemberId { get; private set; }
    public DateTime? ReviewedAt { get; private set; }
    public string? ReviewNote { get; private set; }

    public bool IsActive => Status.IsActive();

    /// <summary>Justificativa de parte do dia (013): intervalo preenchido.</summary>
    public bool IsPartial => StartTime.HasValue && EndTime.HasValue;

    /// <summary>Duração do intervalo em minutos (013); nulo para dia inteiro.</summary>
    public int? PartialMinutes => IsPartial ? (int)(EndTime!.Value - StartTime!.Value).TotalMinutes : null;

    public static DayJustification Create(
        long companyId,
        long memberId,
        DateOnly workDate,
        JustificationType type,
        string? note,
        long createdByMemberId,
        bool approved,
        DateTime utcNow,
        TimeOnly? startTime = null,
        TimeOnly? endTime = null)
    {
        if (!Enum.IsDefined(type))
            throw new ValidationException("type", "Tipo de justificativa inválido.");
        ValidateRange(startTime, endTime);

        return new DayJustification
        {
            CompanyId = companyId,
            MemberId = memberId,
            WorkDate = workDate,
            Type = type,
            Note = Normalize(note, "note"),
            StartTime = startTime,
            EndTime = endTime,
            CreatedByMemberId = createdByMemberId,
            CreatedAt = utcNow,
            Status = approved ? JustificationStatus.Approved : JustificationStatus.Pending,
            // Nascida aprovada (responsável ou dono para si): a decisão é a do próprio registro.
            ReviewedByMemberId = approved ? createdByMemberId : null,
            ReviewedAt = approved ? utcNow : null
        };
    }

    /// <summary>Aprova um pedido aguardando (409 se já decidido).</summary>
    public void Approve(long reviewerMemberId, string? note, DateTime utcNow) =>
        Decide(JustificationStatus.Approved, reviewerMemberId, note, utcNow);

    /// <summary>Recusa um pedido aguardando (409 se já decidido).</summary>
    public void Reject(long reviewerMemberId, string? note, DateTime utcNow) =>
        Decide(JustificationStatus.Rejected, reviewerMemberId, note, utcNow);

    /// <summary>Cancela (autor, aguardando) ou remove (responsável, aguardando ou aprovada) — 409 se inativa.</summary>
    public void Cancel(long memberId, DateTime utcNow)
    {
        if (!IsActive)
            throw new ConflictException(NOT_ACTIVE_MESSAGE);
        Status = JustificationStatus.Cancelled;
        ReviewedByMemberId = memberId;
        ReviewedAt = utcNow;
        ReviewNote = null;
    }

    private void Decide(JustificationStatus decision, long reviewerMemberId, string? note, DateTime utcNow)
    {
        if (Status != JustificationStatus.Pending)
            throw new ConflictException(NOT_PENDING_MESSAGE);
        Status = decision;
        ReviewedByMemberId = reviewerMemberId;
        ReviewedAt = utcNow;
        ReviewNote = Normalize(note, "note");
    }

    /// <summary>Intervalo parcial (013): ambos ou nenhum; fim depois do início (sem cruzar a meia-noite).</summary>
    private static void ValidateRange(TimeOnly? startTime, TimeOnly? endTime)
    {
        if (startTime.HasValue != endTime.HasValue)
            throw new ValidationException(startTime.HasValue ? "endTime" : "startTime", PARTIAL_BOTH_REQUIRED_MESSAGE);
        if (startTime.HasValue && endTime!.Value <= startTime.Value)
            throw new ValidationException("endTime", PARTIAL_RANGE_MESSAGE);
    }

    private static string? Normalize(string? text, string field)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var trimmed = text.Trim();
        if (trimmed.Length > NOTE_MAX_LENGTH)
            throw new ValidationException(field, $"A observação pode ter no máximo {NOTE_MAX_LENGTH} caracteres.");
        return trimmed;
    }
}
