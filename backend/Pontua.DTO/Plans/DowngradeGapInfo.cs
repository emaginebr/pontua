using System.Text.Json.Serialization;

namespace Pontua.DTO.Plans;

/// <summary>Quanto falta para caber no plano de destino (FR-018).</summary>
public class DowngradeGapInfo
{
    [JsonPropertyName("teamsToRemove")]
    public int TeamsToRemove { get; set; }

    /// <summary>Considera as vagas reservadas em convites: revogar convites também reduz este número.</summary>
    [JsonPropertyName("membersToDeactivate")]
    public int MembersToDeactivate { get; set; }

    [JsonPropertyName("seatsInInvitations")]
    public int SeatsInInvitations { get; set; }

    /// <summary>Cargos a excluir ou arquivar (cargo arquivado não conta no limite).</summary>
    [JsonPropertyName("positionsToRemove")]
    public int PositionsToRemove { get; set; }

    [JsonIgnore]
    public bool Fits => TeamsToRemove == 0 && MembersToDeactivate == 0 && PositionsToRemove == 0;
}
