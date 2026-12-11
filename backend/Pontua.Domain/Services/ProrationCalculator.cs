namespace Pontua.Domain.Services;

/// <summary>Cotação de uma troca com crédito proporcional (008, R-03). Valores em centavos.</summary>
/// <param name="ListAmountCents">Preço cheio do destino no catálogo.</param>
/// <param name="ProrationCreditCents">Crédito dos dias não usados do período vigente (0 sem crédito).</param>
/// <param name="ProrationDays">Dias restantes que geraram o crédito.</param>
/// <param name="TotalDays">Dias do período vigente (real: 28–31 no mensal, 365/366 no anual); 0 sem período.</param>
/// <param name="TotalAmountCents">Valor a cobrar: <c>max(list − credit, mínimo)</c>.</param>
/// <param name="MinimumApplied">O total foi elevado ao mínimo por cobrança.</param>
public sealed record ProrationQuote(
    int ListAmountCents,
    int ProrationCreditCents,
    int ProrationDays,
    int TotalDays,
    int TotalAmountCents,
    bool MinimumApplied)
{
    /// <summary>Sem crédito: o total é o preço cheio (elevado ao mínimo, se for menor).</summary>
    public static ProrationQuote NoCredit(int listCents, int minimumCents) =>
        new(listCents, 0, 0, 0, Math.Max(listCents, minimumCents), listCents < minimumCents);
}

/// <summary>
/// Crédito proporcional no upgrade e na troca de mensal para anual (008, research R-03; skill de pagamentos › fluxos §6),
/// função pura testada por tabela. Diverge da skill no período: usa o período <b>real</b> da 004 (meses de calendário), não
/// 30/360 dias fixos.
/// <list type="bullet">
/// <item>Datas em <b>data de Brasília</b> (o chamador converte os instantes).</item>
/// <item><c>totalDays</c> = dias de <paramref name="periodStart"/> até <paramref name="periodEnd"/> (fim exclusivo).</item>
/// <item>O dia do início e o dia da troca contam como usados: <c>remaining = max(0, totalDays − (troca − início + 1))</c>.</item>
/// <item><c>credit = floor(paid × remaining ÷ totalDays)</c> (truncado no centavo).</item>
/// <item><c>total = max(list − credit, mínimo)</c>; o excedente do crédito se perde.</item>
/// <item>Crédito zero: empresa bloqueada, sem cobrança confirmada que abriu o período (<paramref name="paidCents"/> ≤ 0) ou
/// período ainda não iniciado.</item>
/// </list>
/// </summary>
public static class ProrationCalculator
{
    public static ProrationQuote Compute(int paidCents, DateOnly periodStart, DateOnly periodEnd, DateOnly changeDate,
        int listCents, int minimumCents, bool blocked)
    {
        var totalDays = periodEnd.DayNumber - periodStart.DayNumber;
        if (blocked || paidCents <= 0 || totalDays <= 0 || changeDate < periodStart)
            return ProrationQuote.NoCredit(listCents, minimumCents) with { TotalDays = Math.Max(totalDays, 0) };

        var used = changeDate.DayNumber - periodStart.DayNumber + 1;
        var remaining = Math.Max(0, totalDays - used);
        var credit = (int)((long)paidCents * remaining / totalDays);
        var net = listCents - credit;
        return new ProrationQuote(
            listCents,
            credit,
            remaining,
            totalDays,
            Math.Max(net, minimumCents),
            net < minimumCents);
    }
}
