using FluentValidation;
using Pontua.Domain.Services;
using Pontua.DTO.Billing;

namespace Pontua.Domain.Validators;

/// <summary>
/// Dados de cobrança (contracts/api.md › Dados de cobrança, FR-001): nome 2–120, CPF/CNPJ válido quando informado,
/// e-mail até 260. <c>cpfCnpj</c> vazio/ausente só vale quando o perfil já existe (mantém o documento atual): a
/// obrigatoriedade na criação é checada pelo <c>BillingService</c>, que sabe se o perfil existe.
/// </summary>
public class BillingProfileInsertInfoValidator : AbstractValidator<BillingProfileInsertInfo>
{
    public const int NAME_MIN_LENGTH = 2;
    public const int NAME_MAX_LENGTH = 120;
    public const int EMAIL_MAX_LENGTH = 260;

    public const string NAME_REQUIRED_MESSAGE = "Informe o nome ou a razão social.";
    public const string NAME_LENGTH_MESSAGE = "O nome deve ter entre 2 e 120 caracteres.";
    public const string CPF_CNPJ_REQUIRED_MESSAGE = "Informe o CPF ou o CNPJ.";
    public const string CPF_CNPJ_INVALID_MESSAGE = "CPF ou CNPJ inválido.";
    public const string EMAIL_REQUIRED_MESSAGE = "Informe o e-mail de cobrança.";
    public const string EMAIL_INVALID_MESSAGE = "E-mail inválido.";
    public const string EMAIL_LENGTH_MESSAGE = "O e-mail pode ter no máximo 260 caracteres.";

    public BillingProfileInsertInfoValidator()
    {
        RuleFor(x => x.Name)
            .Cascade(CascadeMode.Stop)
            .Must(name => !string.IsNullOrWhiteSpace(name)).WithMessage(NAME_REQUIRED_MESSAGE)
            .Must(name => name!.Trim().Length is >= NAME_MIN_LENGTH and <= NAME_MAX_LENGTH).WithMessage(NAME_LENGTH_MESSAGE);

        RuleFor(x => x.CpfCnpj)
            .Must(BillingDocuments.IsValid).WithMessage(CPF_CNPJ_INVALID_MESSAGE)
            .When(x => !string.IsNullOrWhiteSpace(x.CpfCnpj));

        RuleFor(x => x.Email)
            .Cascade(CascadeMode.Stop)
            .Must(email => !string.IsNullOrWhiteSpace(email)).WithMessage(EMAIL_REQUIRED_MESSAGE)
            .Must(email => email!.Trim().Length <= EMAIL_MAX_LENGTH).WithMessage(EMAIL_LENGTH_MESSAGE)
            .Must(email => email!.Trim().Contains(' ') == false).WithMessage(EMAIL_INVALID_MESSAGE)
            .EmailAddress().WithMessage(EMAIL_INVALID_MESSAGE);
    }
}
