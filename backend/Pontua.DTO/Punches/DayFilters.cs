namespace Pontua.DTO.Punches;

/// <summary>
/// Filtro de dias do histórico (<c>?filter=</c> em <c>GET punches/me</c> e <c>GET members/{memberId}/punches</c>):
/// <c>all</c> (padrão, todos os dias do intervalo), <c>pending</c> (dias com alguma marcação pendente) ou
/// <c>manual</c> (dias com alguma marcação manual, de qualquer status).
/// </summary>
public static class DayFilters
{
    public const string ALL = "all";
    public const string PENDING = "pending";
    public const string MANUAL = "manual";

    public static readonly IReadOnlyList<string> VALUES = new[] { ALL, PENDING, MANUAL };
}
