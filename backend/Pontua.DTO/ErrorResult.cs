using System.Text.Json.Serialization;
using Pontua.DTO.Plans;

namespace Pontua.DTO;

/// <summary>Envelope de erro de toda resposta 4xx (contracts/api.md).</summary>
public class ErrorResult
{
    [JsonPropertyName("sucesso")]
    public bool Sucesso { get; set; }

    [JsonPropertyName("mensagem")]
    public string Mensagem { get; set; } = string.Empty;

    [JsonPropertyName("erros")]
    public List<ErrorItem> Erros { get; set; } = new();

    /// <summary>
    /// Código legível pelo app (004, R-07; 005; 008): <c>plan_limit_*</c>, <c>plan_downgrade_blocked</c>,
    /// <c>payment_unavailable</c>, <c>payment_refused</c>, <c>card_invalid</c>, <c>payer_invalid</c>… Omitido quando nulo.
    /// </summary>
    [JsonPropertyName("codigo")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Codigo { get; set; }

    /// <summary>Diferença para caber no plano de destino (só em <c>plan_downgrade_blocked</c>). Omitido quando nulo.</summary>
    [JsonPropertyName("gap")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DowngradeGapInfo? Gap { get; set; }

    /// <summary>
    /// Dados do erro (008): a cobrança recusada em <c>payment_refused</c> ou a pendente em <c>payment_pending</c>
    /// (<c>PaymentDetailInfo</c>, neutra). Omitido quando nulo.
    /// </summary>
    [JsonPropertyName("dados")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public object? Dados { get; set; }

    /// <summary>Segundos até poder tentar de novo (007: respostas 429). Omitido quando nulo.</summary>
    [JsonPropertyName("retryAfterSeconds")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? RetryAfterSeconds { get; set; }

    /// <summary>Tentativas restantes do código de verificação (007: <c>verification_code_invalid</c>). Omitido quando nulo.</summary>
    [JsonPropertyName("attemptsLeft")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? AttemptsLeft { get; set; }
}

public class ErrorItem
{
    [JsonPropertyName("campo")]
    public string Campo { get; set; } = string.Empty;

    [JsonPropertyName("mensagem")]
    public string Mensagem { get; set; } = string.Empty;
}
