using System.Text.Json.Serialization;

namespace Pontua.DTO.Teams;

/// <summary>Renomear equipe e definir a região (<c>PUT .../teams/{teamId}</c>, só o responsável).</summary>
public class TeamUpdateInfo
{
    private long? _regionId;

    /// <summary>1–80 caracteres (sem espaços nas pontas); único na empresa, sem diferenciar maiúsculas.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Região da equipe (014): id de uma região da empresa ou <c>null</c> para tirar a região. Ausente no JSON = não
    /// muda (ver <see cref="HasRegionId"/>).
    /// </summary>
    [JsonPropertyName("regionId")]
    public long? RegionId
    {
        get => _regionId;
        set
        {
            _regionId = value;
            HasRegionId = true;
        }
    }

    /// <summary><c>true</c> quando <c>regionId</c> veio no corpo (inclusive <c>null</c>).</summary>
    [JsonIgnore]
    public bool HasRegionId { get; private set; }
}
