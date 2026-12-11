namespace Pontua.DTO.Payments;

/// <summary>
/// Assinatura como está no provedor (008, R-05): a rotina diária confere valor e próximo vencimento com o Pontua e
/// reaplica os divergentes (FR-027). Sem dados pessoais nem de cartão.
/// </summary>
public class GatewaySubscriptionInfo
{
    public string ProviderSubscriptionId { get; set; } = string.Empty;

    /// <summary>Valor das próximas cobranças, em centavos.</summary>
    public int AmountCents { get; set; }

    /// <summary>Vencimento da próxima cobrança a ser gerada.</summary>
    public DateOnly? NextDueDate { get; set; }

    /// <summary>Removida/inativa no provedor.</summary>
    public bool Inactive { get; set; }
}
