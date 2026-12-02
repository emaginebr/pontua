using FluentValidation;
using Pontua.DTO.Teams;

namespace Pontua.Domain.Validators;

public class TeamMembersAddInfoValidator : AbstractValidator<TeamMembersAddInfo>
{
    public const string REQUIRED_MESSAGE = "Informe ao menos um membro.";

    public TeamMembersAddInfoValidator()
    {
        RuleFor(x => x.MemberIds)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(REQUIRED_MESSAGE)
            .Must(ids => ids!.Count > 0).WithMessage(REQUIRED_MESSAGE)
            .Must(ids => ids!.Distinct().Count() <= TeamMembersAddInfo.MAX_MEMBERS)
            .WithMessage($"Inclua no máximo {TeamMembersAddInfo.MAX_MEMBERS} membros por vez.")
            .Must(ids => ids!.All(id => id > 0)).WithMessage("Membro inválido.");
    }
}
