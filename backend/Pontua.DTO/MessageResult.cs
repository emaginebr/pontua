using System.Text.Json.Serialization;

namespace Pontua.DTO;

/// <summary>Resposta de sucesso só com uma mensagem fixa (ex.: <c>DELETE saved-card</c>, 008).</summary>
public class MessageResult
{
    [JsonPropertyName("mensagem")]
    public string Mensagem { get; set; } = string.Empty;
}
