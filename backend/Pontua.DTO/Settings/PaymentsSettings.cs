namespace Pontua.DTO.Settings;

/// <summary>
/// Seção <c>Payments</c> (008, research R-05/R-03): regras de negócio do pagamento, independentes do provedor —
/// valor mínimo por cobrança, prazos de PIX/boleto, agenda da conciliação e intervalo mínimo de consulta no polling.
/// Não guarda segredos. Validada na subida (mensagens nomeiam o item, nunca o valor).
/// </summary>
public class PaymentsSettings
{
    public const string SECTION_NAME = "Payments";

    /// <summary>Valor mínimo de uma cobrança, em centavos (padrão R$ 5,00). O total com crédito nunca fica abaixo.</summary>
    public int MinimumChargeCents { get; set; } = 500;

    /// <summary>Validade do PIX, em horas (padrão 24).</summary>
    public int PixExpirationHours { get; set; } = 24;

    /// <summary>Vencimento do boleto: hoje + N dias corridos em data de Brasília (padrão 3).</summary>
    public int BoletoDueDays { get; set; } = 3;

    /// <summary>Atraso da 1ª rodada da conciliação após a subida, em segundos (padrão 60).</summary>
    public int ReconciliationFirstDelaySeconds { get; set; } = 60;

    /// <summary>Intervalo entre rodadas da conciliação, em minutos (padrão 10).</summary>
    public int ReconciliationIntervalMinutes { get; set; } = 10;

    /// <summary>Idade mínima da última consulta para a conciliação reler uma cobrança aberta, em minutos (padrão 5).</summary>
    public int ReconciliationPendingAgeMinutes { get; set; } = 5;

    /// <summary>Máximo de cobranças por rodada da conciliação (padrão 200).</summary>
    public int ReconciliationBatchSize { get; set; } = 200;

    /// <summary>Hora (UTC) a partir da qual a rotina diária roda uma vez por dia (padrão 6).</summary>
    public int DailyRunHourUtc { get; set; } = 6;

    /// <summary>Intervalo mínimo entre consultas ao provedor ao ler uma cobrança aberta, em segundos (padrão 30).</summary>
    public int PollingMinIntervalSeconds { get; set; } = 30;

    /// <summary>Erros de configuração; as mensagens nomeiam o item, nunca o valor.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (MinimumChargeCents <= 0)
            errors.Add("Payments:MinimumChargeCents deve ser maior que zero.");
        if (PixExpirationHours <= 0)
            errors.Add("Payments:PixExpirationHours deve ser maior que zero.");
        if (BoletoDueDays < 1)
            errors.Add("Payments:BoletoDueDays deve ser de pelo menos 1 dia.");
        if (ReconciliationFirstDelaySeconds < 0)
            errors.Add("Payments:ReconciliationFirstDelaySeconds não pode ser negativo.");
        if (ReconciliationIntervalMinutes <= 0)
            errors.Add("Payments:ReconciliationIntervalMinutes deve ser maior que zero.");
        if (ReconciliationPendingAgeMinutes < 0)
            errors.Add("Payments:ReconciliationPendingAgeMinutes não pode ser negativo.");
        if (ReconciliationBatchSize <= 0)
            errors.Add("Payments:ReconciliationBatchSize deve ser maior que zero.");
        if (DailyRunHourUtc is < 0 or > 23)
            errors.Add("Payments:DailyRunHourUtc deve estar entre 0 e 23.");
        if (PollingMinIntervalSeconds < 0)
            errors.Add("Payments:PollingMinIntervalSeconds não pode ser negativo.");
        return errors;
    }
}
