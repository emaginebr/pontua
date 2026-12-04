namespace Pontua.Domain.Services;

/// <summary>Email mascarado para logs e telas (ex.: <c>ana@ex.com</c> → <c>a***@ex.com</c>; 007).</summary>
public static class EmailMask
{
    public static string Mask(string? email)
    {
        var value = (email ?? string.Empty).Trim();
        var at = value.LastIndexOf('@');
        if (at <= 0 || at == value.Length - 1)
            return "***";
        return $"{value[0]}***{value[at..]}";
    }
}
