namespace Pontua.Domain.Enums;

/// <summary>
/// Abrangência de um feriado (014, data-model.md): empresa inteira, uma região (equipes com essa região) ou uma
/// equipe. Gravado como <c>integer</c>; na API, string camelCase (<c>company</c>, <c>region</c>, <c>team</c>).
/// </summary>
public enum HolidayScope
{
    Company = 1,
    Region = 2,
    Team = 3
}
