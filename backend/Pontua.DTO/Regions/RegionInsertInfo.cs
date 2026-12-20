using System.Text.Json.Serialization;

namespace Pontua.DTO.Regions;

/// <summary>Criar ou renomear região (<c>POST .../regions</c>, <c>PUT .../regions/{regionId}</c>; só o responsável).</summary>
public class RegionInsertInfo
{
    /// <summary>1–80 caracteres (sem espaços nas pontas); único na empresa, sem diferenciar maiúsculas.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
}
