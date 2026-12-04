using FluentValidation;
using Pontua.DTO.Invitations;

namespace Pontua.Domain.Validators;

public class InvitationInsertInfoValidator : AbstractValidator<InvitationInsertInfo>
{
    public InvitationInsertInfoValidator()
    {
        RuleFor(x => x.PositionId)
            .NotNull().WithMessage("O cargo do convite é obrigatório.")
            .GreaterThan(0).WithMessage("O cargo do convite é obrigatório.");

        RuleFor(x => x.ExpiresInDays)
            .InclusiveBetween(InvitationInsertInfo.MIN_EXPIRES_IN_DAYS, InvitationInsertInfo.MAX_EXPIRES_IN_DAYS)
            .WithMessage($"A validade do convite deve ser de {InvitationInsertInfo.MIN_EXPIRES_IN_DAYS} a " +
                         $"{InvitationInsertInfo.MAX_EXPIRES_IN_DAYS} dias.")
            .When(x => x.ExpiresInDays.HasValue);

        RuleFor(x => x.MaxUses)
            .InclusiveBetween(InvitationInsertInfo.MIN_MAX_USES, InvitationInsertInfo.MAX_MAX_USES)
            .WithMessage($"O convite pode ser usado por {InvitationInsertInfo.MIN_MAX_USES} a " +
                         $"{InvitationInsertInfo.MAX_MAX_USES} pessoas.")
            .When(x => x.MaxUses.HasValue);

        // 007 (R-09): opcional; quando informado, email válido de até 254 caracteres.
        RuleFor(x => x.InviteeEmail!.Trim())
            .MaximumLength(UserRules.EMAIL_MAX_LENGTH)
            .WithMessage($"O email do convidado pode ter no máximo {UserRules.EMAIL_MAX_LENGTH} caracteres.")
            .EmailAddress().WithMessage("Email do convidado inválido.")
            .OverridePropertyName("inviteeEmail")
            .When(x => !string.IsNullOrWhiteSpace(x.InviteeEmail));
    }
}
