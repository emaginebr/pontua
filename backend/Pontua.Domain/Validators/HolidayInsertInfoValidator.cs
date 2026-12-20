using FluentValidation;
using Pontua.Domain.Models;
using Pontua.DTO.Holidays;

namespace Pontua.Domain.Validators;

/// <summary>
/// Cadastro de feriado (014, contracts/api.md): data obrigatória, nome 1..80, abrangência <c>company|region|team</c> e
/// <c>regionId</c>/<c>teamId</c> só (e obrigatoriamente) na abrangência correspondente.
/// </summary>
public class HolidayInsertInfoValidator : AbstractValidator<HolidayInsertInfo>
{
    public const string DATE_REQUIRED_MESSAGE = "Informe a data do feriado.";

    public HolidayInsertInfoValidator()
    {
        RuleFor(x => x.Date).NotNull().WithMessage(DATE_REQUIRED_MESSAGE);
        RuleFor(x => x.Name).HolidayName();
        RuleFor(x => x.Scope)
            .Must(scope => HolidayRules.TryParseScope(scope, out _)).WithMessage(Holiday.SCOPE_INVALID_MESSAGE);

        When(x => HolidayRules.TryParseScope(x.Scope, out _), () =>
        {
            RuleFor(x => x.RegionId).NotNull().When(x => IsScope(x, HolidayInfo.SCOPE_REGION))
                .WithMessage(Holiday.REGION_REQUIRED_MESSAGE);
            RuleFor(x => x.RegionId).Null().When(x => !IsScope(x, HolidayInfo.SCOPE_REGION))
                .WithMessage(Holiday.REGION_NOT_ALLOWED_MESSAGE);
            RuleFor(x => x.TeamId).NotNull().When(x => IsScope(x, HolidayInfo.SCOPE_TEAM))
                .WithMessage(Holiday.TEAM_REQUIRED_MESSAGE);
            RuleFor(x => x.TeamId).Null().When(x => !IsScope(x, HolidayInfo.SCOPE_TEAM))
                .WithMessage(Holiday.TEAM_NOT_ALLOWED_MESSAGE);
        });
    }

    private static bool IsScope(HolidayInsertInfo info, string scope) =>
        string.Equals(info.Scope?.Trim(), scope, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Renomear feriado (014): nome 1..80.</summary>
public class HolidayUpdateInfoValidator : AbstractValidator<HolidayUpdateInfo>
{
    public HolidayUpdateInfoValidator()
    {
        RuleFor(x => x.Name).HolidayName();
    }
}
