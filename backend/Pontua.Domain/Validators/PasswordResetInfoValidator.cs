using FluentValidation;
using Pontua.DTO.Auth;

namespace Pontua.Domain.Validators;

public class PasswordResetInfoValidator : AbstractValidator<PasswordResetInfo>
{
    public PasswordResetInfoValidator()
    {
        RuleFor(x => x.Token)
            .NotEmpty().WithMessage("Link de redefinição inválido.")
            .MaximumLength(UserRules.TOKEN_MAX_LENGTH).WithMessage("Link de redefinição inválido.");
        RuleFor(x => x.Password).NewPassword();
        RuleFor(x => x.PasswordConfirmation).PasswordConfirmation(x => x.Password);
    }
}
