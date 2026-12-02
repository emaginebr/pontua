using System.Text.Json.Serialization;

namespace Pontua.DTO.Teams;

/// <summary>Renomear equipe (<c>PUT .../teams/{teamId}</c>, só o responsável).</summary>
public class TeamUpdateInfo
{
    /// <summary>1–80 caracteres (sem espaços nas pontas); único na empresa, sem diferenciar maiúsculas.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
}
