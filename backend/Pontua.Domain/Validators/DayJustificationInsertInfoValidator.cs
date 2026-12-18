using FluentValidation;
using Pontua.DTO.Justifications;

namespace Pontua.Domain.Validators;

/// <summary>
/// Justificativa de dia (012): data obrigatória, tipo entre <c>dayOff</c>, <c>holiday</c> e <c>medical</c>, observação
/// opcional até 500 caracteres. Vínculo e dia de trabalho dependem da jornada e ficam no serviço (400).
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
    }
}
