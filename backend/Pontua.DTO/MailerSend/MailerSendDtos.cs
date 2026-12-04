using System.Text.Json.Serialization;

namespace Pontua.DTO.MailerSend;

// DTOs da API REST v1 da MailerSend (skill dotnet-mailersend). JSON em snake_case, como a API; nulos são omitidos.
// O Pontua usa só POST /v1/email com HTML + texto renderizados por ele mesmo (007, R-01): sem template hospedado,
// personalization, agendamento nem bulk.

public class MailerSendRecipientInfo
{
    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string? Name { get; set; }
}

public class MailerSendEmailInfo
{
    [JsonPropertyName("from")]
    public MailerSendRecipientInfo? From { get; set; }

    [JsonPropertyName("to")]
    public List<MailerSendRecipientInfo> To { get; set; } = new();

    [JsonPropertyName("reply_to")]
    public MailerSendRecipientInfo? ReplyTo { get; set; }

    [JsonPropertyName("subject")]
    public string? Subject { get; set; }

    [JsonPropertyName("html")]
    public string? Html { get; set; }

    [JsonPropertyName("text")]
    public string? Text { get; set; }

    /// <summary>Até 5 tags, cada uma ≤ 191 caracteres.</summary>
    [JsonPropertyName("tags")]
    public List<string>? Tags { get; set; }

    [JsonPropertyName("settings")]
    public MailerSendTrackingSettings? Settings { get; set; }
}

public class MailerSendTrackingSettings
{
    [JsonPropertyName("track_clicks")]
    public bool? TrackClicks { get; set; }

    [JsonPropertyName("track_opens")]
    public bool? TrackOpens { get; set; }

    [JsonPropertyName("track_content")]
    public bool? TrackContent { get; set; }
}

/// <summary>Resultado de um envio aceito (202).</summary>
public class MailerSendResult
{
    /// <summary><c>x-message-id</c> (nulo quando todos os destinatários foram suprimidos).</summary>
    public string? MessageId { get; set; }

    /// <summary><c>x-send-paused</c>: o envio ficou pausado na conta.</summary>
    public bool Paused { get; set; }

    /// <summary>Quantidade de destinatários suprimidos (blocklist, bounce, spam...). Os emails não são guardados.</summary>
    public int SuppressedCount { get; set; }

    /// <summary><c>ALL_SUPPRESSED</c>: nenhum destinatário recebeu.</summary>
    public bool AllSuppressed { get; set; }

    /// <summary><c>x-apiquota-remaining</c>: requisições restantes na cota diária.</summary>
    public int? QuotaRemaining { get; set; }
}

public class MailerSendErrorInfo
{
    [JsonPropertyName("message")]
    public string? Message { get; set; }

    [JsonPropertyName("errors")]
    public Dictionary<string, List<string>>? Errors { get; set; }
}

public class MailerSendWarningResponse
{
    [JsonPropertyName("message")]
    public string? Message { get; set; }

    [JsonPropertyName("warnings")]
    public List<MailerSendWarningInfo>? Warnings { get; set; }
}

public class MailerSendWarningInfo
{
    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("warning")]
    public string? Warning { get; set; }

    [JsonPropertyName("recipients")]
    public List<MailerSendSuppressedRecipientInfo>? Recipients { get; set; }
}

public class MailerSendSuppressedRecipientInfo
{
    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("reasons")]
    public List<string>? Reasons { get; set; }
}
