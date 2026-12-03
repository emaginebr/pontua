namespace Pontua.DTO.Settings;

/// <summary>
/// Seção <c>Payment</c> (004/005, R-09). <c>Payment__Provider</c> escolhe o provedor: <c>asaas</c> (obrigatório em
/// Production) ou <c>simulated</c> (padrão fora de Production: dev, testes e Docker sem chave). Com o simulado,
/// <c>Payment__SimulatedResult</c> = <c>approve</c> (padrão) aprova toda cobrança e <c>decline</c> recusa.
/// </summary>
public class PaymentSettings
{
    public const string SECTION = "Payment";
    public const string APPROVE = "approve";
    public const string DECLINE = "decline";

    public const string PROVIDER_SIMULATED = "simulated";
    public const string PROVIDER_ASAAS = "asaas";

    /// <summary><c>asaas</c> ou <c>simulated</c>; vazio = <c>simulated</c> fora de Production (em Production é erro).</summary>
    public string? Provider { get; set; }

    public string SimulatedResult { get; set; } = APPROVE;

    /// <summary>A simulação está configurada para recusar.</summary>
    public bool Declines => string.Equals(SimulatedResult?.Trim(), DECLINE, StringComparison.OrdinalIgnoreCase);

    /// <summary>Provedor normalizado (minúsculo, sem espaços); vazio quando não configurado.</summary>
    public string NormalizedProvider => Provider?.Trim().ToLowerInvariant() ?? string.Empty;

    /// <summary>O provedor efetivo é o Asaas.</summary>
    public bool UsesAsaas => NormalizedProvider == PROVIDER_ASAAS;

    /// <summary>
    /// Erros da escolha do provedor (FR-020/FR-022): valor desconhecido; em Production, provedor ausente ou
    /// <c>simulated</c>. A validação das chaves do Asaas fica em <see cref="AsaasSettings.Validate"/>.
    /// </summary>
    public IReadOnlyList<string> Validate(bool isProduction)
    {
        var errors = new List<string>();
        var provider = NormalizedProvider;
        if (provider.Length > 0 && provider != PROVIDER_ASAAS && provider != PROVIDER_SIMULATED)
            errors.Add("Payment:Provider inválido. Use asaas ou simulated.");
        else if (isProduction && provider.Length == 0)
            errors.Add("Payment:Provider é obrigatório em Production (use asaas).");
        else if (isProduction && provider == PROVIDER_SIMULATED)
            errors.Add("Payment:Provider = simulated não é permitido em Production (use asaas).");
        return errors;
    }
}
