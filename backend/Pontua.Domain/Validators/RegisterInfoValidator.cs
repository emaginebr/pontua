using FluentValidation;
using Pontua.DTO.Auth;

namespace Pontua.Domain.Validators;

public class RegisterInfoValidator : AbstractValidator<RegisterInfo>
{
    public RegisterInfoValidator()
    {
        RuleFor(x => x.Name).UserName();
        RuleFor(x => x.Email).UserEmail();
        RuleFor(x => x.Password).NewPassword();
        RuleFor(x => x.PasswordConfirmation).PasswordConfirmation(x => x.Password); // 007, FR-007
        RuleFor(x => x.InvitationToken!).MaximumLength(UserRules.TOKEN_MAX_LENGTH).WithMessage("Convite inválido.")
            .When(x => x.InvitationToken != null);
    }
}
