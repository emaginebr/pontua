using FluentValidation;
using Pontua.DTO.Teams;

namespace Pontua.Domain.Validators;

public static class TeamRules
{
    public const string NAME_REQUIRED_MESSAGE = "O nome da equipe é obrigatório.";

    /// <summary>Nome da equipe: obrigatório e com no máximo 80 caracteres, desconsiderando espaços nas pontas.</summary>
    public static IRuleBuilderOptions<T, string> TeamName<T>(this IRuleBuilder<T, string> rule) =>
        rule.Must(name => !string.IsNullOrWhiteSpace(name)).WithMessage(NAME_REQUIRED_MESSAGE)
            .Must(name => name == null || name.Trim().Length <= TeamInsertInfo.NAME_MAX_LENGTH)
            .WithMessage($"O nome da equipe pode ter no máximo {TeamInsertInfo.NAME_MAX_LENGTH} caracteres.");
}
