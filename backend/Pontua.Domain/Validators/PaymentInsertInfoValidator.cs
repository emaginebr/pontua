using FluentValidation;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Services;
using Pontua.DTO.Billing;

namespace Pontua.Domain.Validators;

/// <summary>
/// Bloco de pagamento (008, contracts/api.md › <c>PaymentInsertInfo</c>; regras em <see cref="PaymentCardRules"/>).
/// Mensagens fixas da tabela do contrato — nenhuma repete o valor recebido (FR-018). Cartão digitado exige o cartão e,
/// do titular, CEP, número do endereço e telefone; nome, e-mail e CPF/CNPJ do titular são opcionais (vazios = dados de
/// cobrança da empresa, completados no serviço) e validados quando preenchidos. O cartão salvo dispensa cartão e titular
/// (e não aceita <c>saveCard</c>). A validade usa a data de Brasília: o mês
/// corrente ainda vale.
/// </summary>
public class PaymentInsertInfoValidator : AbstractValidator<PaymentInsertInfo>
{
    public const int HOLDER_NAME_MIN_LENGTH = 2;
    public const int HOLDER_NAME_MAX_LENGTH = 100;
    public const int ADDRESS_NUMBER_MAX_LENGTH = 10;

    public const string METHOD_INVALID_MESSAGE = "Forma de pagamento inválida.";
    public const string NUMBER_INVALID_MESSAGE = "Número do cartão inválido.";
    public const string HOLDER_NAME_MESSAGE = "Informe o nome impresso no cartão.";
    public const string EXPIRY_MESSAGE = "Validade do cartão vencida.";
    public const string CCV_MESSAGE = "Código de segurança inválido.";
    public const string HOLDER_FULL_NAME_MESSAGE = "Informe o nome do titular do cartão.";
    public const string CPF_CNPJ_MESSAGE = "CPF ou CNPJ inválido.";
    public const string EMAIL_MESSAGE = "E-mail inválido.";
    public const string POSTAL_CODE_MESSAGE = "CEP inválido.";
    public const string PHONE_MESSAGE = "Telefone inválido.";
    public const string ADDRESS_NUMBER_MESSAGE = "Informe o número do endereço.";
    public const string SAVE_CARD_MESSAGE = "O cartão salvo só vale no pagamento com cartão de crédito.";
    public const string USE_SAVED_CARD_MESSAGE = "Para usar o cartão salvo, não envie os dados de outro cartão.";

    /// <summary>Brasília (UTC−3, sem horário de verão desde 2019): referência do "mês corrente" da validade.</summary>
    private static readonly TimeSpan BRASILIA_OFFSET = TimeSpan.FromHours(-3);

    private static readonly string[] METHODS =
        { PaymentInsertInfo.METHOD_PIX, PaymentInsertInfo.METHOD_BOLETO, PaymentInsertInfo.METHOD_CREDIT_CARD };

    public PaymentInsertInfoValidator(IClock clock)
    {
        RuleFor(x => x.Method)
            .Must(method => method != null && METHODS.Contains(method.Trim(), StringComparer.OrdinalIgnoreCase))
            .WithMessage(METHOD_INVALID_MESSAGE);

        // saveCard só com cartão digitado.
        RuleFor(x => x.SaveCard)
            .Must((info, save) => !save || (info.IsCreditCard && !info.UseSavedCard))
            .WithMessage(SAVE_CARD_MESSAGE);

        // useSavedCard só com creditCard e sem outro cartão/titular/saveCard.
        RuleFor(x => x.UseSavedCard)
            .Must((info, use) => !use || (info.IsCreditCard && info.CreditCard == null && info.CreditCardHolder == null && !info.SaveCard))
            .WithMessage(USE_SAVED_CARD_MESSAGE);

        When(x => x.IsCreditCard && !x.UseSavedCard, () =>
        {
            RuleFor(x => x.CreditCard == null ? null : x.CreditCard.Number)
                .Must(PaymentCardRules.IsValidNumber).WithMessage(NUMBER_INVALID_MESSAGE)
                .OverridePropertyName("CreditCard.Number");

            RuleFor(x => x.CreditCard == null ? null : x.CreditCard.HolderName)
                .Must(name => !string.IsNullOrWhiteSpace(name)
                              && name.Trim().Length is >= HOLDER_NAME_MIN_LENGTH and <= HOLDER_NAME_MAX_LENGTH)
                .WithMessage(HOLDER_NAME_MESSAGE)
                .OverridePropertyName("CreditCard.HolderName");

            RuleFor(x => x.CreditCard == null ? null : x.CreditCard.ExpiryMonth)
                .Must(PaymentCardRules.IsValidMonth).WithMessage(EXPIRY_MESSAGE)
                .OverridePropertyName("CreditCard.ExpiryMonth");

            RuleFor(x => x.CreditCard)
                .Must(card => card != null && PaymentCardRules.IsNotExpired(card.ExpiryMonth, card.ExpiryYear, Today(clock)))
                .WithMessage(EXPIRY_MESSAGE)
                .OverridePropertyName("CreditCard.ExpiryYear");

            RuleFor(x => x.CreditCard == null ? null : x.CreditCard.Ccv)
                .Must(PaymentCardRules.IsValidCcv).WithMessage(CCV_MESSAGE)
                .OverridePropertyName("CreditCard.Ccv");

            // name, email e cpfCnpj do titular são opcionais (vazios = dados de cobrança da empresa); preenchidos, valem as regras.
            RuleFor(x => x.CreditCardHolder == null ? null : x.CreditCardHolder.Name)
                .Must(name => name!.Trim().Length is >= HOLDER_NAME_MIN_LENGTH and <= HOLDER_NAME_MAX_LENGTH)
                .WithMessage(HOLDER_FULL_NAME_MESSAGE)
                .OverridePropertyName("CreditCardHolder.Name")
                .When(x => !string.IsNullOrWhiteSpace(x.CreditCardHolder?.Name));

            RuleFor(x => x.CreditCardHolder == null ? null : x.CreditCardHolder.CpfCnpj)
                .Must(BillingDocuments.IsValid).WithMessage(CPF_CNPJ_MESSAGE)
                .OverridePropertyName("CreditCardHolder.CpfCnpj")
                .When(x => !string.IsNullOrWhiteSpace(x.CreditCardHolder?.CpfCnpj));

            RuleFor(x => x.CreditCardHolder == null ? null : x.CreditCardHolder.Email)
                .Cascade(CascadeMode.Stop)
                .Must(email => !email!.Trim().Contains(' ')).WithMessage(EMAIL_MESSAGE)
                .EmailAddress().WithMessage(EMAIL_MESSAGE)
                .OverridePropertyName("CreditCardHolder.Email")
                .When(x => !string.IsNullOrWhiteSpace(x.CreditCardHolder?.Email));

            RuleFor(x => x.CreditCardHolder == null ? null : x.CreditCardHolder.PostalCode)
                .Must(PaymentCardRules.IsValidPostalCode).WithMessage(POSTAL_CODE_MESSAGE)
                .OverridePropertyName("CreditCardHolder.PostalCode");

            RuleFor(x => x.CreditCardHolder == null ? null : x.CreditCardHolder.AddressNumber)
                .Must(number => !string.IsNullOrWhiteSpace(number) && number.Trim().Length <= ADDRESS_NUMBER_MAX_LENGTH)
                .WithMessage(ADDRESS_NUMBER_MESSAGE)
                .OverridePropertyName("CreditCardHolder.AddressNumber");

            RuleFor(x => x.CreditCardHolder == null ? null : x.CreditCardHolder.Phone)
                .Must(PaymentCardRules.IsValidPhone).WithMessage(PHONE_MESSAGE)
                .OverridePropertyName("CreditCardHolder.Phone");
        });
    }

    private static DateOnly Today(IClock clock) => DateOnly.FromDateTime(clock.UtcNow + BRASILIA_OFFSET);
}
