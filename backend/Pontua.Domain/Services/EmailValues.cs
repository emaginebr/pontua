using System.Globalization;
using Pontua.Domain.Enums;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;

namespace Pontua.Domain.Services;

/// <summary>Formatação dos valores dos templates de email (007, <c>docs/design/emails/README.md</c> › Tipos e chaves).</summary>
public static class EmailValues
{
    /// <summary>Fuso do texto "horário de Brasília" (usuário não tem fuso próprio).</summary>
    public const string BRASILIA_TIME_ZONE = "America/Sao_Paulo";

    private static readonly CultureInfo PT_BR = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Primeira palavra do nome; se vazio, o nome inteiro.</summary>
    public static string FirstName(string? name)
    {
        var trimmed = (name ?? string.Empty).Trim();
        var first = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return string.IsNullOrEmpty(first) ? trimmed : first;
    }

    /// <summary><c>dd/MM/yyyy 'às' HH:mm</c> no fuso informado.</summary>
    public static string DateTime(ICompanyClock clock, System.DateTime utc, string timeZoneId) =>
        clock.ToLocal(utc, timeZoneId).ToString("dd/MM/yyyy 'às' HH:mm", PT_BR);

    /// <summary><c>dd/MM/yyyy</c> da data local do instante no fuso informado.</summary>
    public static string Date(ICompanyClock clock, System.DateTime utc, string timeZoneId) =>
        clock.LocalDate(utc, timeZoneId).ToString("dd/MM/yyyy", PT_BR);

    /// <summary>Nome do plano com a periodicidade quando pago (<c>Empresa anual</c>, <c>Equipe mensal</c>, <c>Grátis</c>).</summary>
    public static string PlanName(PlanCode plan, BillingPeriod? period)
    {
        var name = PlanCatalog.Get(plan).Name;
        if (plan == PlanCode.Free || period == null)
            return name;
        return $"{name} {(period == BillingPeriod.Yearly ? "anual" : "mensal")}";
    }

    /// <summary>Valor em BRL com a periodicidade (<c>R$ 959,00/ano</c>, <c>R$ 99,90/mês</c>); espaço comum após o símbolo.</summary>
    public static string Amount(int amountCents, BillingPeriod? period)
    {
        var value = "R$ " + (amountCents / 100m).ToString("N2", PT_BR);
        return period switch
        {
            BillingPeriod.Yearly => value + "/ano",
            BillingPeriod.Monthly => value + "/mês",
            _ => value
        };
    }
}
