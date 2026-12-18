using FluentValidation;
using Pontua.Domain.Models;
using Pontua.DTO.Justifications;

namespace Pontua.Domain.Validators;

/// <summary>
/// Justificativa de dia (012): data obrigatória, tipo entre <c>dayOff</c>, <c>holiday</c> e <c>medical</c>, observação
/// opcional até 500 caracteres e intervalo parcial opcional (013). Vínculo e dia de trabalho dependem da jornada e ficam no serviço (400).
/// </summary>
public class DayJustificationInsertInfoValidator : AbstractValidator<DayJustificationInsertInfo>
{
    public static readonly IReadOnlyList<string> TYPES = new[]
    {
        DayJustificationInfo.TYPE_DAY_OFF, DayJustificationInfo.TYPE_HOLIDAY, DayJustificationInfo.TYPE_MEDICAL
    };

    public DayJustificationInsertInfoValidator()
    {
        RuleFor(x => x.Date)
            .NotNull().WithMessage("A data é obrigatória.");

        RuleFor(x => x.Type)
            .Must(t => t != null && TYPES.Contains(t))
            .WithMessage("Tipo inválido. Use dayOff, holiday ou medical.");

        RuleFor(x => x.Note!.Trim().Length)
            .LessThanOrEqualTo(DayJustificationInsertInfo.NOTE_MAX_LENGTH)
            .OverridePropertyName("note")
            .WithMessage($"A observação pode ter no máximo {DayJustificationInsertInfo.NOTE_MAX_LENGTH} caracteres.")
            .When(x => x.Note != null);

        // Parte do dia (013): ambos ou nenhum; fim depois do início.
        RuleFor(x => x.StartTime)
            .NotNull().WithMessage(DayJustification.PARTIAL_BOTH_REQUIRED_MESSAGE)
            .When(x => x.EndTime != null);

        RuleFor(x => x.EndTime)
            .NotNull().WithMessage(DayJustification.PARTIAL_BOTH_REQUIRED_MESSAGE)
            .When(x => x.StartTime != null);

        RuleFor(x => x.EndTime)
            .Must((x, end) => end > x.StartTime)
            .WithMessage(DayJustification.PARTIAL_RANGE_MESSAGE)
            .When(x => x.StartTime != null && x.EndTime != null);
    }
}
