using FluentValidation;
using Pontua.Domain.Enums;
using Pontua.Domain.Models;
using Pontua.DTO.Holidays;

namespace Pontua.Domain.Validators;

public static class HolidayRules
{
    /// <summary>Nome do feriado: obrigatório e com no máximo 80 caracteres, desconsiderando espaços nas pontas.</summary>
    public static IRuleBuilderOptions<T, string?> HolidayName<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(name => !string.IsNullOrWhiteSpace(name)).WithMessage(Holiday.NAME_REQUIRED_MESSAGE)
            .Must(name => name == null || name.Trim().Length <= Holiday.NAME_MAX_LENGTH).WithMessage(Holiday.NAME_TOO_LONG_MESSAGE);

    /// <summary><c>company</c>/<c>region</c>/<c>team</c> (sem diferenciar maiúsculas) → <see cref="HolidayScope"/>.</summary>
    public static bool TryParseScope(string? value, out HolidayScope scope)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case HolidayInfo.SCOPE_COMPANY:
                scope = HolidayScope.Company;
                return true;
            case HolidayInfo.SCOPE_REGION:
                scope = HolidayScope.Region;
                return true;
            case HolidayInfo.SCOPE_TEAM:
                scope = HolidayScope.Team;
                return true;
            default:
                scope = default;
                return false;
        }
    }
}
