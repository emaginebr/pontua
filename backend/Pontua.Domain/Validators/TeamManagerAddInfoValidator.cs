using FluentValidation;
using Pontua.DTO.Teams;

namespace Pontua.Domain.Validators;

public class TeamManagerAddInfoValidator : AbstractValidator<TeamManagerAddInfo>
{
    public TeamManagerAddInfoValidator()
    {
        RuleFor(x => x.MemberId)
            .NotNull().WithMessage("Informe o membro.")
            .GreaterThan(0).WithMessage("Informe o membro.");
    }
}
