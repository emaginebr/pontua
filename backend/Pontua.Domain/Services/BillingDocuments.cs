namespace Pontua.Domain.Services;

/// <summary>
/// CPF/CNPJ dos dados de cobrança (005, R-07): normalização, dígitos verificadores e máscara de exibição (FR-024).
/// Puro, sem I/O. Nunca registre o documento em log.
/// </summary>
public static class BillingDocuments
{
    public static string OnlyDigits(string? value) =>
        value == null ? string.Empty : new string(value.Where(char.IsAsciiDigit).ToArray());

    /// <summary>
    /// Aceita CPF ou CNPJ com ou sem máscara: só dígitos, pontuação (<c>.</c>, <c>-</c>, <c>/</c>) e espaços; 11 ou 14
    /// dígitos com dígitos verificadores válidos.
    /// </summary>
    public static bool IsValid(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Any(c => !char.IsAsciiDigit(c) && c is not ('.' or '-' or '/' or ' ')))
            return false;
        var digits = OnlyDigits(value);
        return digits.Length switch
        {
            11 => IsValidCpf(digits),
            14 => IsValidCnpj(digits),
            _ => false
        };
    }

    public static bool IsValidCpf(string digits)
    {
        if (digits.Length != 11 || digits.Distinct().Count() == 1)
            return false;
        var numbers = digits.Select(c => c - '0').ToArray();
        return numbers[9] == CpfDigit(numbers, 9) && numbers[10] == CpfDigit(numbers, 10);
    }

    public static bool IsValidCnpj(string digits)
    {
        if (digits.Length != 14 || digits.Distinct().Count() == 1)
            return false;
        var numbers = digits.Select(c => c - '0').ToArray();
        int[] first = { 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2 };
        int[] second = { 6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2 };
        return numbers[12] == CnpjDigit(numbers, first) && numbers[13] == CnpjDigit(numbers, second);
    }

    /// <summary>CPF <c>***.456.789-**</c>; CNPJ <c>12.***.***/0001-**</c>; outro tamanho → só asteriscos.</summary>
    public static string Mask(string digits) => digits.Length switch
    {
        11 => $"***.{digits[3..6]}.{digits[6..9]}-**",
        14 => $"{digits[..2]}.***.***/{digits[8..12]}-**",
        _ => new string('*', digits.Length)
    };

    private static int CpfDigit(int[] numbers, int length)
    {
        var sum = 0;
        for (var i = 0; i < length; i++)
            sum += numbers[i] * (length + 1 - i);
        var rest = sum * 10 % 11;
        return rest == 10 ? 0 : rest;
    }

    private static int CnpjDigit(int[] numbers, int[] weights)
    {
        var sum = weights.Select((weight, i) => numbers[i] * weight).Sum();
        var rest = sum % 11;
        return rest < 2 ? 0 : 11 - rest;
    }
}
