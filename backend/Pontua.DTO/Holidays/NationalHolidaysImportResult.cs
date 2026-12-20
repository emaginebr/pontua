using System.Text.Json.Serialization;

namespace Pontua.DTO.Holidays;

/// <summary>Resultado da importação dos feriados nacionais (<c>POST .../holidays/national?year=</c>).</summary>
public class NationalHolidaysImportResult
{
    /// <summary>Feriados nacionais incluídos agora.</summary>
    [JsonPropertyName("added")]
    public int Added { get; set; }

    /// <summary>Já existentes (importados antes ou cadastrados à mão na mesma data para a empresa inteira).</summary>
    [JsonPropertyName("skipped")]
    public int Skipped { get; set; }
}
