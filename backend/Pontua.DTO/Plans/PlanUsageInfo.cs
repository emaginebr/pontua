using System.Text.Json.Serialization;

namespace Pontua.DTO.Plans;

/// <summary>Uso atual: membros ativos, vagas reservadas em convites ativos, equipes não excluídas e cargos não arquivados.</summary>
public class PlanUsageInfo
{
    [JsonPropertyName("members")]
    public int Members { get; set; }

    [JsonPropertyName("reservedSeats")]
    public int ReservedSeats { get; set; }

    [JsonPropertyName("teams")]
    public int Teams { get; set; }

    /// <summary>Cargos não arquivados.</summary>
    [JsonPropertyName("positions")]
    public int Positions { get; set; }
}
