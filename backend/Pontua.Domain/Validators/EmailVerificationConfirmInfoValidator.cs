using FluentValidation;
using Pontua.DTO.Auth;

namespace Pontua.Domain.Validators;

/// <summary>Formato do código (6 dígitos); formato errado não gasta tentativa (007, FR-009).</summary>
public class EmailVerificationConfirmInfoValidator : AbstractValidator<EmailVerificationConfirmInfo>
{
    public EmailVerificationConfirmInfoValidator()
    {
        RuleFor(x => x.Code)
            .NotEmpty().WithMessage("Informe o código.")
            .Matches("^[0-9]{6}$").WithMessage("O código tem 6 dígitos.");
    }
}
