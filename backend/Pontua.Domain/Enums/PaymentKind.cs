namespace Pontua.Domain.Enums;

/// <summary>Motivo da cobrança (005, <c>payments.kind</c>).</summary>
public enum PaymentKind : short
{
    /// <summary>Grátis → plano pago.</summary>
    Contract = 1,

    /// <summary>Upgrade ou mensal → anual entre planos pagos.</summary>
    Change = 2,

    /// <summary>Cobrança do próximo período gerada pela assinatura recorrente.</summary>
    Renewal = 3
}
