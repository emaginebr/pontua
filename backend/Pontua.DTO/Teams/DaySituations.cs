namespace Pontua.DTO.Teams;

/// <summary>Situação do colaborador hoje (<c>CollaboratorStatus.daySituation</c>, research R-08 da 003).</summary>
public static class DaySituations
{
    /// <summary>Dia útil com marcações efetivas em número ímpar (em andamento).</summary>
    public const string WORKING = "working";

    /// <summary>Dia útil sem nenhuma marcação efetiva.</summary>
    public const string MISSING = "missing";

    /// <summary>Dia útil com marcações efetivas em número par.</summary>
    public const string COMPLETE = "complete";

    /// <summary>Não é dia útil (ou o membro não tem jornada).</summary>
    public const string DAY_OFF = "dayOff";

    /// <summary>O cargo do membro não registra ponto hoje.</summary>
    public const string NO_PUNCH = "noPunch";

    public static readonly IReadOnlyList<string> ALL = new[] { WORKING, MISSING, COMPLETE, DAY_OFF, NO_PUNCH };
}
