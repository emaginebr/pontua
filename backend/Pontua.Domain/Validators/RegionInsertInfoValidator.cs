using FluentValidation;
using Pontua.Domain.Models;
using Pontua.DTO.Regions;

namespace Pontua.Domain.Validators;

/// <summary>Nome da região (014): obrigatório, até 80 caracteres sem os espaços das pontas.</summary>
public class RegionInsertInfoValidator : AbstractValidator<RegionInsertInfo>
{
    public const string NAME_REQUIRED_MESSAGE = "O nome da região é obrigatório.";
    public static readonly string NAME_TOO_LONG_MESSAGE = $"O nome da região pode ter no máximo {Region.NAME_MAX_LENGTH} caracteres.";

    public RegionInsertInfoValidator()
    {
        RuleFor(x => x.Name)
            .Must(name => !string.IsNullOrWhiteSpace(name)).WithMessage(NAME_REQUIRED_MESSAGE)
            .Must(name => name == null || name.Trim().Length <= Region.NAME_MAX_LENGTH).WithMessage(NAME_TOO_LONG_MESSAGE);
    }
}
