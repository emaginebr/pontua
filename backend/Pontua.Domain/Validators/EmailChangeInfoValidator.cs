using FluentValidation;
using Pontua.DTO.Auth;

namespace Pontua.Domain.Validators;

public class EmailChangeInfoValidator : AbstractValidator<EmailChangeInfo>
{
    public EmailChangeInfoValidator()
    {
        RuleFor(x => x.Email).UserEmail();
    }
}
