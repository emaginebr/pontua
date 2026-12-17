namespace Pontua.DTO.Punches;

/// <summary>
/// Filtro de dias do histórico (<c>?filter=</c> em <c>GET punches/me</c> e <c>GET members/{memberId}/punches</c>):
/// <c>all</c> (padrão, todos os dias do intervalo), <c>pending</c> (dias com alguma marcação aguardando aprovação),
/// <c>manual</c> (dias com alguma marcação manual, de qualquer status) ou <c>issues</c> (dias com pendência:
/// <c>issue</c> diferente de <c>null</c>, ver <see cref="DayIssues"/>).
/// </summary>
public static class DayFilters
{
    public const string ALL = "all";
    public const string PENDING = "pending";
    public const string MANUAL = "manual";
    public const string ISSUES = "issues";

    public static readonly IReadOnlyList<string> VALUES = new[] { ALL, PENDING, MANUAL, ISSUES };
}
