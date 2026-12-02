using FluentValidation;
using Pontua.DTO.Teams;

namespace Pontua.Domain.Validators;

public class TeamInsertInfoValidator : AbstractValidator<TeamInsertInfo>
{
    public TeamInsertInfoValidator()
    {
        RuleFor(x => x.Name).TeamName();
    }
}
