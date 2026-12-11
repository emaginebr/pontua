namespace Pontua.DTO.Settings;

/// <summary>Ambiente do Asaas: contas, chaves e URLs são separados por ambiente (skill dotnet-asaas).</summary>
public enum AsaasEnvironment
{
    Sandbox = 0,
    Production = 1
}

/// <summary>
/// Seção <c>Asaas</c> (005, R-01/R-09; 008, R-07/R-08). <c>ApiKey</c> e <c>WebhookToken</c> só em secrets/variáveis
/// (<c>Asaas__ApiKey</c>, <c>Asaas__WebhookToken</c>), nunca no Git; sem <c>ApiKey</c> o pagamento fica desligado. As mensagens de <see cref="Validate"/> nomeiam o
/// item, nunca o valor (FR-020, SC-005).
/// </summary>
public class AsaasSettings
{
    public const string SECTION_NAME = "Asaas";
    public const string SANDBOX_API_URL = "https://api-sandbox.asaas.com/v3/";
    public const string PRODUCTION_API_URL = "https://api.asaas.com/v3/";
    public const string SANDBOX_KEY_PREFIX = "$aact_hmlg_";
    public const string PRODUCTION_KEY_PREFIX = "$aact_prod_";
    public const string DEFAULT_USER_AGENT = "Pontua";

    /// <summary>Sandbox (padrão, inclusive em produção até decisão explícita — FR-019) ou Production.</summary>
    public AsaasEnvironment Environment { get; set; } = AsaasEnvironment.Sandbox;

    /// <summary>Chave de API do ambiente escolhido. Só em secrets/env, nunca no Git.</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>Opcional: sobrescreve a URL do ambiente (ex.: proxy). Vazio = URL padrão do ambiente.</summary>
    public string? ApiUrl { get; set; }

    /// <summary>Token que o Asaas envia no header <c>asaas-access-token</c> de cada webhook.</summary>
    public string WebhookToken { get; set; } = string.Empty;

    /// <summary>Identifica a aplicação no header <c>User-Agent</c> (obrigatório no Asaas).</summary>
    public string UserAgent { get; set; } = DEFAULT_USER_AGENT;

    public int TimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// Integração ligada: há chave de API (008, R-07). Sem chave, com <c>Payment:Provider = asaas</c>, a API sobe com o
    /// pagamento desligado (<c>DisabledPaymentGatewayAppService</c>), inclusive em Production.
    /// </summary>
    public bool IsEnabled => !string.IsNullOrWhiteSpace(ApiKey);

    public bool IsProduction => Environment == AsaasEnvironment.Production;

    public string ResolveApiUrl()
    {
        var url = string.IsNullOrWhiteSpace(ApiUrl)
            ? (IsProduction ? PRODUCTION_API_URL : SANDBOX_API_URL)
            : ApiUrl.Trim();
        return url.EndsWith('/') ? url : url + "/";
    }

    /// <summary>
    /// Erros de configuração. As mensagens nomeiam o item, nunca o valor. Sem chave = pagamento desligado (sem erro de
    /// chave/token, 008 R-07); com chave: prefixo compatível com o ambiente e <c>WebhookToken</c> obrigatório.
    /// </summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        var key = ApiKey?.Trim() ?? string.Empty;
        if (key.Length > 0)
        {
            if (IsProduction && key.StartsWith(SANDBOX_KEY_PREFIX, StringComparison.Ordinal))
                errors.Add("Asaas:ApiKey é uma chave de Sandbox e Asaas:Environment = Production.");
            else if (!IsProduction && key.StartsWith(PRODUCTION_KEY_PREFIX, StringComparison.Ordinal))
                errors.Add("Asaas:ApiKey é uma chave de Produção e Asaas:Environment = Sandbox.");

            if (string.IsNullOrWhiteSpace(WebhookToken))
                errors.Add("Asaas:WebhookToken é obrigatório quando Asaas:ApiKey está configurada (use a variável Asaas__WebhookToken).");
        }

        if (!Uri.TryCreate(ResolveApiUrl(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            errors.Add("Asaas:ApiUrl deve ser um endereço HTTPS.");
        if (TimeoutSeconds <= 0)
            errors.Add("Asaas:TimeoutSeconds deve ser maior que zero.");
        if (string.IsNullOrWhiteSpace(UserAgent))
            errors.Add("Asaas:UserAgent é obrigatório.");
        return errors;
    }
}
