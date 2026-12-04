namespace Pontua.DTO.Settings;

/// <summary>
/// Seção <c>Email</c> (007, R-02/R-03). <c>Email__Provider</c> = <c>mailersend</c> (obrigatório em Production) ou
/// <c>log</c> (padrão fora de Production: registra tipo, destinatário mascarado e assunto, sem enviar). O dispatcher do
/// outbox pode ser desligado (<c>Email__DispatcherEnabled=false</c>) em testes e ferramentas.
/// </summary>
public class EmailSettings
{
    public const string SECTION_NAME = "Email";
    public const string PROVIDER_LOG = "log";
    public const string PROVIDER_MAILERSEND = "mailersend";

    /// <summary><c>mailersend</c> ou <c>log</c>; vazio = <c>log</c> fora de Production (em Production é erro).</summary>
    public string? Provider { get; set; }

    /// <summary>Liga o <c>EmailDispatcherService</c> (padrão: ligado).</summary>
    public bool DispatcherEnabled { get; set; } = true;

    /// <summary>Intervalo de varredura do outbox, em segundos (padrão 10).</summary>
    public int DispatcherIntervalSeconds { get; set; } = 10;

    /// <summary>Mensagens por lote (padrão 20).</summary>
    public int DispatcherBatchSize { get; set; } = 20;

    public string NormalizedProvider => Provider?.Trim().ToLowerInvariant() ?? string.Empty;

    public bool UsesMailerSend => NormalizedProvider == PROVIDER_MAILERSEND;

    /// <summary>Erros da escolha do provedor. Nomeiam o item, nunca o valor.</summary>
    public IReadOnlyList<string> Validate(bool isProduction)
    {
        var errors = new List<string>();
        var provider = NormalizedProvider;
        if (provider.Length > 0 && provider != PROVIDER_MAILERSEND && provider != PROVIDER_LOG)
            errors.Add("Email:Provider inválido. Use mailersend ou log.");
        else if (isProduction && provider.Length == 0)
            errors.Add("Email:Provider é obrigatório em Production (use mailersend).");
        else if (isProduction && provider == PROVIDER_LOG)
            errors.Add("Email:Provider = log não é permitido em Production (use mailersend).");
        if (DispatcherIntervalSeconds <= 0)
            errors.Add("Email:DispatcherIntervalSeconds deve ser maior que zero.");
        if (DispatcherBatchSize is <= 0 or > 500)
            errors.Add("Email:DispatcherBatchSize deve estar entre 1 e 500.");
        return errors;
    }
}
