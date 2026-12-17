namespace Pontua.DTO.Punches;

/// <summary>
/// Motivo principal de um dia com pendência (<c>DayRecord.issue</c>, <c>PendingPanelMember.situation</c>), calculado
/// por uma regra única no domínio (<c>DayIssueClassifier</c>), com prioridade
/// <c>pending</c> &gt; <c>incomplete</c> &gt; <c>missing</c>:
/// <list type="bullet">
/// <item><c>pending</c>: alguma marcação aguardando aprovação (qualquer dia até hoje, inclusive hoje);</item>
/// <item><c>incomplete</c>: dia anterior a hoje, membro ativo, número ímpar de marcações válidas/aprovadas;</item>
/// <item><c>missing</c>: dia útil anterior a hoje, membro ativo, sem nenhuma marcação efetiva.</item>
/// </list>
/// </summary>
public static class DayIssues
{
    public const string PENDING = "pending";
    public const string INCOMPLETE = "incomplete";
    public const string MISSING = "missing";

    public static readonly IReadOnlyList<string> VALUES = new[] { PENDING, INCOMPLETE, MISSING };
}
