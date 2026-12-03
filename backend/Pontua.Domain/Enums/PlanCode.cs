namespace Pontua.Domain.Enums;

/// <summary>Plano do catálogo (R-01), gravado como <c>smallint</c>. A ordem do enum é a ordem dos planos.</summary>
public enum PlanCode : short
{
    Free = 0,
    Team = 1,
    Business = 2,
    Unlimited = 3
}
