using System.Text.Json.Serialization;

namespace Pontua.DTO.Holidays;

/// <summary>Feriado que vale para o membro no dia (<c>DayRecord.holiday</c>).</summary>
public class DayHolidayInfo
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary><c>company</c>, <c>region</c> ou <c>team</c>.</summary>
    [JsonPropertyName("scope")]
    public string Scope { get; set; } = HolidayInfo.SCOPE_COMPANY;
}
