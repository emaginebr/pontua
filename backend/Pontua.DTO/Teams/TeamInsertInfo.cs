using System.Text.Json.Serialization;

namespace Pontua.DTO.Teams;

/// <summary>Criação de equipe (<c>POST .../teams</c>, só o responsável).</summary>
public class TeamInsertInfo
{
    public const int NAME_MAX_LENGTH = 80;

    /// <summary>1–80 caracteres (sem espaços nas pontas); único na empresa, sem diferenciar maiúsculas.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
}
