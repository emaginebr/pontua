using System.Text.Json.Serialization;

namespace Pontua.DTO.Holidays;

/// <summary>Cadastro de feriado (<c>POST .../holidays</c>, só o responsável).</summary>
public class HolidayInsertInfo
{
    /// <summary>Dia local da empresa (<c>yyyy-MM-dd</c>).</summary>
    [JsonPropertyName("date")]
    public DateOnly? Date { get; set; }

    /// <summary>1–80 caracteres (sem espaços nas pontas).</summary>
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    /// <summary><c>company</c>, <c>region</c> ou <c>team</c>.</summary>
    [JsonPropertyName("scope")]
    public string? Scope { get; set; }

    /// <summary>Obrigatório (e só aceito) quando <c>scope = region</c>.</summary>
    [JsonPropertyName("regionId")]
    public long? RegionId { get; set; }

    /// <summary>Obrigatório (e só aceito) quando <c>scope = team</c>.</summary>
    [JsonPropertyName("teamId")]
    public long? TeamId { get; set; }
}
