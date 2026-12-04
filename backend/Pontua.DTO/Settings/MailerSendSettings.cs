namespace Pontua.DTO.Settings;

/// <summary>
/// Seção <c>MailerSend</c> (007, R-01; skill dotnet-mailersend). <c>ApiToken</c> só em secrets/variáveis
/// (<c>MailerSend__ApiToken</c>), nunca no Git. As mensagens de <see cref="Validate"/> nomeiam o item, nunca o valor.
/// </summary>
public class MailerSendSettings
{
    public const string SECTION_NAME = "MailerSend";
    public const string DEFAULT_API_URL = "https://api.mailersend.com/v1/";
    public const string DEFAULT_FROM_NAME = "Pontua";

    /// <summary>Token da API (escopo Email: Full access). Só em secrets/env.</summary>
    public string ApiToken { get; set; } = string.Empty;

    /// <summary>Vazio = <see cref="DEFAULT_API_URL"/>.</summary>
    public string? ApiUrl { get; set; }

    /// <summary>Remetente de um domínio verificado na MailerSend.</summary>
    public string FromEmail { get; set; } = string.Empty;

    public string FromName { get; set; } = DEFAULT_FROM_NAME;

    public int TimeoutSeconds { get; set; } = 30;

    public string ResolveApiUrl()
    {
        var url = string.IsNullOrWhiteSpace(ApiUrl) ? DEFAULT_API_URL : ApiUrl.Trim();
        return url.EndsWith('/') ? url : url + "/";
    }

    /// <summary>Erros de configuração (só quando o provedor é a MailerSend). Nomeiam o item, nunca o valor.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(ApiToken))
            errors.Add("MailerSend:ApiToken é obrigatório (use a variável MailerSend__ApiToken).");
        var from = FromEmail?.Trim() ?? string.Empty;
        if (from.Length == 0)
            errors.Add("MailerSend:FromEmail é obrigatório (remetente de domínio verificado).");
        else if (from.IndexOf('@') <= 0 || from.IndexOf('@') == from.Length - 1 || from.Contains(' '))
            errors.Add("MailerSend:FromEmail não é um email válido.");
        if (!string.IsNullOrEmpty(FromName) && (FromName.Contains('<') || FromName.Contains('>')))
            errors.Add("MailerSend:FromName não pode conter < ou >.");
        if (!Uri.TryCreate(ResolveApiUrl(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            errors.Add("MailerSend:ApiUrl deve ser um endereço HTTPS.");
        if (TimeoutSeconds <= 0)
            errors.Add("MailerSend:TimeoutSeconds deve ser maior que zero.");
        return errors;
    }
}
