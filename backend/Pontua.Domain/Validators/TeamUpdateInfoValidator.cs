using FluentValidation;
using Pontua.DTO.Teams;

namespace Pontua.Domain.Validators;

public class TeamUpdateInfoValidator : AbstractValidator<TeamUpdateInfo>
{
    public TeamUpdateInfoValidator()
    {
        RuleFor(x => x.Name).TeamName();
    }
}
