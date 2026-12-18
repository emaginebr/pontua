using System.Text.Json.Serialization;

namespace Pontua.DTO.Justifications;

/// <summary>Membro referenciado numa justificativa (<c>{ memberId, name }</c>).</summary>
public class MemberRef
{
    [JsonPropertyName("memberId")]
    public long MemberId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
}
