using FluentValidation;
using Pontua.DTO.Auth;

namespace Pontua.Domain.Validators;

public class PasswordForgotInfoValidator : AbstractValidator<PasswordForgotInfo>
{
    public PasswordForgotInfoValidator()
    {
        RuleFor(x => x.Email).UserEmail();
    }
}
