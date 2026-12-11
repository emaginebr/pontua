namespace Pontua.Domain.Services;

/// <summary>
/// Regras puras dos dados de cartão e do titular (008, R-09; espelhadas em <c>frontend/src/utils/cardRules.ts</c>): Luhn
/// com 13–19 dígitos, validade (o mês corrente ainda vale; ano com 2 ou 4 dígitos), CVV 3–4, CEP 8 e telefone 10–11
/// dígitos. Nenhum método devolve ou registra o valor recebido; a bandeira serve só para log mascarado e exibição.
/// </summary>
public static class PaymentCardRules
{
    public const int CARD_MIN_DIGITS = 13;
    public const int CARD_MAX_DIGITS = 19;
    public const int POSTAL_CODE_DIGITS = 8;
    public const int PHONE_MIN_DIGITS = 10;
    public const int PHONE_MAX_DIGITS = 11;

    /// <summary>Só os dígitos ASCII (espaços, pontos e traços saem).</summary>
    public static string OnlyDigits(string? value) =>
        value == null ? string.Empty : new string(value.Where(char.IsAsciiDigit).ToArray());

    /// <summary>13–19 dígitos (separadores aceitos) com dígito verificador de Luhn válido.</summary>
    public static bool IsValidNumber(string? number)
    {
        if (string.IsNullOrWhiteSpace(number) || number.Any(c => !char.IsAsciiDigit(c) && c is not (' ' or '-' or '.')))
            return false;
        var digits = OnlyDigits(number);
        return digits.Length is >= CARD_MIN_DIGITS and <= CARD_MAX_DIGITS && PassesLuhn(digits);
    }

    /// <summary>Algoritmo de Luhn sobre uma sequência só de dígitos.</summary>
    public static bool PassesLuhn(string digits)
    {
        var sum = 0;
        var doubleIt = false;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var d = digits[i] - '0';
            if (doubleIt)
            {
                d *= 2;
                if (d > 9)
                    d -= 9;
            }

            sum += d;
            doubleIt = !doubleIt;
        }

        return digits.Length > 0 && sum % 10 == 0;
    }

    /// <summary>Mês 1–12 (com ou sem zero à esquerda).</summary>
    public static bool IsValidMonth(string? month) =>
        TryParseMonth(month, out _);

    /// <summary>Ano com 2 dígitos (→ 20xx) ou 4 dígitos.</summary>
    public static bool IsValidYear(string? year) =>
        TryParseYear(year, out _);

    /// <summary>Validade não vencida em <paramref name="today"/>: o mês corrente ainda vale.</summary>
    public static bool IsNotExpired(string? month, string? year, DateOnly today)
    {
        if (!TryParseMonth(month, out var m) || !TryParseYear(year, out var y))
            return false;
        return y > today.Year || (y == today.Year && m >= today.Month);
    }

    /// <summary>CVV com 3 ou 4 dígitos.</summary>
    public static bool IsValidCcv(string? ccv) =>
        !string.IsNullOrEmpty(ccv) && ccv.All(char.IsAsciiDigit) && ccv.Length is 3 or 4;

    /// <summary>CEP com 8 dígitos (com ou sem hífen).</summary>
    public static bool IsValidPostalCode(string? postalCode) =>
        !string.IsNullOrWhiteSpace(postalCode)
        && postalCode.All(c => char.IsAsciiDigit(c) || c is '-' or '.' or ' ')
        && OnlyDigits(postalCode).Length == POSTAL_CODE_DIGITS;

    /// <summary>Telefone com DDD: 10 ou 11 dígitos (parênteses, espaços e traços aceitos).</summary>
    public static bool IsValidPhone(string? phone) =>
        !string.IsNullOrWhiteSpace(phone)
        && phone.All(c => char.IsAsciiDigit(c) || c is '(' or ')' or '-' or ' ' or '+')
        && OnlyDigits(phone).Length is >= PHONE_MIN_DIGITS and <= PHONE_MAX_DIGITS;

    /// <summary>
    /// Bandeira provável pelo prefixo (só para exibição/log mascarado; a bandeira gravada é a devolvida pelo provedor):
    /// <c>VISA</c>, <c>MASTERCARD</c>, <c>AMEX</c>, <c>ELO</c>, <c>HIPERCARD</c>, <c>DINERS</c>, <c>DISCOVER</c>,
    /// <c>JCB</c> ou <c>UNKNOWN</c>.
    /// </summary>
    public static string DetectBrand(string? number)
    {
        var d = OnlyDigits(number);
        if (d.Length < 2)
            return "UNKNOWN";

        // Elo e Hipercard antes de Visa/Master: alguns prefixos se sobrepõem.
        string[] elo = { "401178", "401179", "431274", "438935", "451416", "457393", "457631", "457632", "504175", "506699",
            "5067", "509", "627780", "636297", "636368", "650", "6516", "6550" };
        if (elo.Any(d.StartsWith))
            return "ELO";
        if (d.StartsWith("606282") || d.StartsWith("3841"))
            return "HIPERCARD";
        if (d.StartsWith("34") || d.StartsWith("37"))
            return "AMEX";
        if (d.StartsWith("36") || d.StartsWith("38") || (d.Length >= 3 && int.Parse(d[..3]) is >= 300 and <= 305))
            return "DINERS";
        if (d.StartsWith("6011") || d.StartsWith("65"))
            return "DISCOVER";
        if (d.Length >= 4 && int.Parse(d[..4]) is >= 3528 and <= 3589)
            return "JCB";
        if (d[0] == '4')
            return "VISA";
        var two = int.Parse(d[..2]);
        if (two is >= 51 and <= 55)
            return "MASTERCARD";
        if (d.Length >= 4 && int.Parse(d[..4]) is >= 2221 and <= 2720)
            return "MASTERCARD";
        return "UNKNOWN";
    }

    /// <summary>Últimos 4 dígitos (para exibição "•••• 4242") ou vazio.</summary>
    public static string Last4(string? number)
    {
        var digits = OnlyDigits(number);
        return digits.Length >= 4 ? digits[^4..] : string.Empty;
    }

    /// <summary>Texto seguro para log: bandeira + final (ex.: <c>VISA ••••4242</c>), nunca o número.</summary>
    public static string MaskForLog(string? number) => $"{DetectBrand(number)} ••••{Last4(number)}";

    private static bool TryParseMonth(string? month, out int value)
    {
        value = 0;
        return !string.IsNullOrWhiteSpace(month) && month.Trim().Length <= 2 && month.Trim().All(char.IsAsciiDigit)
               && int.TryParse(month.Trim(), out value) && value is >= 1 and <= 12;
    }

    private static bool TryParseYear(string? year, out int value)
    {
        value = 0;
        var y = year?.Trim();
        if (string.IsNullOrEmpty(y) || !y.All(char.IsAsciiDigit) || y.Length is not (2 or 4) || !int.TryParse(y, out value))
            return false;
        if (y.Length == 2)
            value += 2000;
        return value is >= 2000 and <= 2099;
    }
}
