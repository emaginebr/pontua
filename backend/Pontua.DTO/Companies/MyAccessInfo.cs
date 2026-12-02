using System.Text.Json.Serialization;
using Pontua.DTO.Teams;

namespace Pontua.DTO.Companies;

/// <summary>Acesso do usuário chamador na empresa (R-03; equipes: R-09 da 003).</summary>
public class MyAccessInfo
{
    [JsonPropertyName("memberId")]
    public long MemberId { get; set; }

    [JsonPropertyName("isOwner")]
    public bool IsOwner { get; set; }

    /// <summary>Equipes ativas que o membro gerencia, por nome.</summary>
    [JsonPropertyName("managedTeams")]
    public List<TeamRef> ManagedTeams { get; set; } = new();

    /// <summary>Equipes ativas de que o membro é colaborador.</summary>
    [JsonPropertyName("teamIds")]
    public List<long> TeamIds { get; set; } = new();

    /// <summary>O cargo vigente hoje registra ponto.</summary>
    [JsonPropertyName("recordsPunchesToday")]
    public bool RecordsPunchesToday { get; set; } = true;

    /// <summary>Aviso de substituição dos gestores por cargo — só <c>true</c> para o responsável, até dispensá-lo.</summary>
    [JsonPropertyName("teamsMigrationNotice")]
    public bool TeamsMigrationNotice { get; set; }
}
