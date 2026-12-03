namespace Pontua.DTO.Payments;

/// <summary>
/// Ajuste da assinatura no provedor (R-03: downgrade agendado, cancelamento do agendamento, troca do meio). Só os
/// campos informados mudam.
/// </summary>
public class GatewaySubscriptionUpdate
{
    public int? AmountCents { get; set; }

    /// <summary><c>monthly</c> ou <c>yearly</c>.</summary>
    public string? BillingPeriod { get; set; }

    /// <summary><c>pix</c>, <c>boleto</c> ou <c>creditCard</c>.</summary>
    public string? Method { get; set; }

    /// <summary>Última data de cobrança (downgrade para o Grátis).</summary>
    public DateOnly? EndDate { get; set; }

    /// <summary>Remove a data final (cancelamento do downgrade para o Grátis).</summary>
    public bool ClearEndDate { get; set; }

    /// <summary>Próximo vencimento (alinha o ciclo do provedor com o fim da vigência no Pontua).</summary>
    public DateOnly? NextDueDate { get; set; }

    /// <summary>Aplica valor/meio também às cobranças já geradas e pendentes.</summary>
    public bool UpdatePendingPayments { get; set; }
}
