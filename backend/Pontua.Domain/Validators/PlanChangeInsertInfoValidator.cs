using FluentValidation;
using Pontua.Domain.Services;
using Pontua.DTO.Plans;

namespace Pontua.Domain.Validators;

/// <summary>
/// Troca de plano: plano do catálogo, periodicidade obrigatória salvo para o Grátis e meio de pagamento válido quando
/// informado (contracts/api.md).
/// </summary>
public class PlanChangeInsertInfoValidator : AbstractValidator<PlanChangeInsertInfo>
{
    public const string PLAN_REQUIRED_MESSAGE = "Informe o plano.";
    public const string PLAN_INVALID_MESSAGE = "Plano inválido. Use free, team, business ou unlimited.";
    public const string PERIOD_REQUIRED_MESSAGE = "Informe a periodicidade: monthly ou yearly.";
    public const string PERIOD_INVALID_MESSAGE = "Periodicidade inválida. Use monthly ou yearly.";
    public const string PAYMENT_METHOD_INVALID_MESSAGE = "Meio de pagamento inválido. Use pix, boleto ou creditCard.";

    public PlanChangeInsertInfoValidator()
    {
        RuleFor(x => x.Plan)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(PLAN_REQUIRED_MESSAGE)
            .Must(plan => PlanCatalog.ParsePlan(plan) != null).WithMessage(PLAN_INVALID_MESSAGE);

        RuleFor(x => x.BillingPeriod)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(PERIOD_REQUIRED_MESSAGE)
            .Must(period => PlanCatalog.ParseBillingPeriod(period) != null).WithMessage(PERIOD_INVALID_MESSAGE)
            .When(x => PlanCatalog.ParsePlan(x.Plan) is { } plan && plan != Enums.PlanCode.Free);

        // 005: opcional aqui (a obrigatoriedade depende de a troca valer já — checada no serviço); se vier, é válido.
        RuleFor(x => x.PaymentMethod)
            .Must(method => PaymentMapper.ParseMethod(method) != null).WithMessage(PAYMENT_METHOD_INVALID_MESSAGE)
            .When(x => !string.IsNullOrWhiteSpace(x.PaymentMethod) && PlanCatalog.ParsePlan(x.Plan) != Enums.PlanCode.Free);
    }
}
