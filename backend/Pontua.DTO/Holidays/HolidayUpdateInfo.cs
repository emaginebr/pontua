using System.Text.Json.Serialization;

namespace Pontua.DTO.Holidays;

/// <summary>Renomear feriado (<c>PUT .../holidays/{holidayId}</c>); data e abrangência não mudam.</summary>
public class HolidayUpdateInfo
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }
}
