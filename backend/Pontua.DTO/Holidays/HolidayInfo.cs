using System.Text.Json.Serialization;

namespace Pontua.DTO.Holidays;

/// <summary>Feriado na listagem do ano (<c>GET .../holidays?year=</c>).</summary>
public class HolidayInfo
{
    public const string SCOPE_COMPANY = "company";
    public const string SCOPE_REGION = "region";
    public const string SCOPE_TEAM = "team";

    [JsonPropertyName("holidayId")]
    public long HolidayId { get; set; }

    /// <summary>Dia local da empresa (<c>yyyy-MM-dd</c>).</summary>
    [JsonPropertyName("date")]
    public DateOnly Date { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary><c>company</c>, <c>region</c> ou <c>team</c>.</summary>
    [JsonPropertyName("scope")]
    public string Scope { get; set; } = SCOPE_COMPANY;

    /// <summary>Região do feriado regional; nula nos demais.</summary>
    [JsonPropertyName("region")]
    public HolidayTargetRef? Region { get; set; }

    /// <summary>Equipe do feriado de equipe; nula nos demais.</summary>
    [JsonPropertyName("team")]
    public HolidayTargetRef? Team { get; set; }

    /// <summary>Importado como feriado nacional.</summary>
    [JsonPropertyName("national")]
    public bool National { get; set; }
}

/// <summary>Região ou equipe do feriado (<c>{ id, name }</c>).</summary>
public class HolidayTargetRef
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
}
