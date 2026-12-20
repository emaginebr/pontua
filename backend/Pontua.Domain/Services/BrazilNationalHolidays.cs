namespace Pontua.Domain.Services;

/// <summary>Feriado nacional calculado: chave estável (<c>national_key</c>), data e nome.</summary>
public sealed record NationalHoliday(string Key, DateOnly Date, string Name);

/// <summary>
/// Feriados nacionais do Brasil de um ano (014, R-05), calculados no código: os fixos e os móveis pela Páscoa
/// (algoritmo de Meeus/Jones/Butcher, calendário gregoriano) — Carnaval segunda e terça (Páscoa −48/−47),
/// Sexta-feira Santa (−2) e Corpus Christi (+60). O Dia Nacional de Zumbi e da Consciência Negra (20/11) é
/// feriado nacional a partir de 2024 (Lei 14.759/2023).
/// </summary>
public static class BrazilNationalHolidays
{
    public const int MIN_YEAR = 2000;
    public const int MAX_YEAR = 2100;
    public const int BLACK_CONSCIOUSNESS_SINCE = 2024;

    /// <summary>Feriados nacionais de <paramref name="year"/>, por data.</summary>
    public static IReadOnlyList<NationalHoliday> For(int year)
    {
        if (year < MIN_YEAR || year > MAX_YEAR)
            throw new ArgumentOutOfRangeException(nameof(year), year, $"Ano fora do intervalo {MIN_YEAR}–{MAX_YEAR}.");

        var easter = Easter(year);
        var list = new List<NationalHoliday>
        {
            new("new-year", new DateOnly(year, 1, 1), "Confraternização Universal"),
            new("carnival-monday", easter.AddDays(-48), "Carnaval (segunda-feira)"),
            new("carnival-tuesday", easter.AddDays(-47), "Carnaval (terça-feira)"),
            new("good-friday", easter.AddDays(-2), "Sexta-feira Santa"),
            new("tiradentes", new DateOnly(year, 4, 21), "Tiradentes"),
            new("labour-day", new DateOnly(year, 5, 1), "Dia do Trabalho"),
            new("corpus-christi", easter.AddDays(60), "Corpus Christi"),
            new("independence", new DateOnly(year, 9, 7), "Independência do Brasil"),
            new("our-lady-aparecida", new DateOnly(year, 10, 12), "Nossa Senhora Aparecida"),
            new("all-souls", new DateOnly(year, 11, 2), "Finados"),
            new("republic", new DateOnly(year, 11, 15), "Proclamação da República"),
            new("christmas", new DateOnly(year, 12, 25), "Natal")
        };
        if (year >= BLACK_CONSCIOUSNESS_SINCE)
            list.Add(new("black-consciousness", new DateOnly(year, 11, 20), "Dia Nacional de Zumbi e da Consciência Negra"));

        return list.OrderBy(h => h.Date).ToList();
    }

    /// <summary>Domingo de Páscoa (gregoriano), pelo algoritmo de Meeus/Jones/Butcher.</summary>
    public static DateOnly Easter(int year)
    {
        var a = year % 19;
        var b = year / 100;
        var c = year % 100;
        var d = b / 4;
        var e = b % 4;
        var f = (b + 8) / 25;
        var g = (b - f + 1) / 3;
        var h = (19 * a + b - d - g + 15) % 30;
        var i = c / 4;
        var k = c % 4;
        var l = (32 + 2 * e + 2 * i - h - k) % 7;
        var m = (a + 11 * h + 22 * l) / 451;
        var month = (h + l - 7 * m + 114) / 31;
        var day = (h + l - 7 * m + 114) % 31 + 1;
        return new DateOnly(year, month, day);
    }
}
