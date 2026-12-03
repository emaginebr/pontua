using Pontua.Domain.Enums;

namespace Pontua.Domain.Models;

/// <summary>Plano do catálogo fixo (R-01). Limites nulos = ilimitado; valores em centavos.</summary>
public sealed record PlanDefinition(
    PlanCode Code,
    string Name,
    int? MaxTeams,
    int? MaxMembers,
    int? MaxPositions,
    int MonthlyCents,
    int YearlyCents)
{
    /// <summary>Ordem do plano (Grátis = 0 … Ilimitado = 3).</summary>
    public int Order => (int)Code;

    public bool IsFree => Code == PlanCode.Free;

    /// <summary>Desconto do anual sobre 12 mensalidades, em %, com uma casa (16,7 / 20 / 25); 0 no Grátis.</summary>
    public double YearlyDiscountPercent => MonthlyCents == 0
        ? 0
        : Math.Round((1 - YearlyCents / (MonthlyCents * 12.0)) * 100, 1);

    /// <summary>Valor cobrado por período (0 no Grátis).</summary>
    public int PriceCents(BillingPeriod? period) => period switch
    {
        null => 0,
        BillingPeriod.Yearly => YearlyCents,
        _ => MonthlyCents
    };
}
