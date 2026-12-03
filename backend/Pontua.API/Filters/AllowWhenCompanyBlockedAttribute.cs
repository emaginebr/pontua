namespace Pontua.API.Filters;

/// <summary>
/// Ação mutável permitida com a empresa bloqueada por falta de pagamento (005, R-06, contracts/api.md › "Ações
/// permitidas com a empresa bloqueada"). Lista de permitidas: toda ação nova nasce bloqueada.
/// </summary>
[AttributeUsage(AttributeTargets.Method, Inherited = true)]
public sealed class AllowWhenCompanyBlockedAttribute : Attribute
{
}
