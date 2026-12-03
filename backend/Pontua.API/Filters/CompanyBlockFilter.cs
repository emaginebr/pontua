using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Pontua.API.Extensions;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;

namespace Pontua.API.Filters;

/// <summary>
/// Bloqueio da empresa (005, R-06): recusa com 422 <c>company_blocked</c> toda requisição mutável
/// (POST/PUT/PATCH/DELETE) a rotas <c>api/companies/{companyId}/…</c> de empresa bloqueada, salvo ações com
/// <see cref="AllowWhenCompanyBlockedAttribute"/>. Caso comum: uma leitura indexada da assinatura. Mensagem por papel
/// (responsável ou demais); quem não é membro ativo segue para a ação (que responde 404 sem revelar a empresa).
/// </summary>
public sealed class CompanyBlockFilter : IAsyncActionFilter
{
    public const string COMPANY_ID_ROUTE_KEY = "companyId";

    private static readonly HashSet<string> MUTATING_METHODS = new(StringComparer.OrdinalIgnoreCase) { "POST", "PUT", "PATCH", "DELETE" };

    private readonly ISubscriptionService _subscriptionService;
    private readonly ICompanyAccessPolicy _accessPolicy;

    public CompanyBlockFilter(ISubscriptionService subscriptionService, ICompanyAccessPolicy accessPolicy)
    {
        _subscriptionService = subscriptionService;
        _accessPolicy = accessPolicy;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var refusal = await CheckAsync(context);
        if (refusal != null)
        {
            context.Result = refusal;
            return;
        }

        await next();
    }

    private async Task<IActionResult?> CheckAsync(ActionExecutingContext context)
    {
        if (!MUTATING_METHODS.Contains(context.HttpContext.Request.Method) || IsAllowed(context.ActionDescriptor))
            return null;
        if (!context.RouteData.Values.TryGetValue(COMPANY_ID_ROUTE_KEY, out var raw) || !long.TryParse(raw?.ToString(), out var companyId))
            return null;
        if (await _subscriptionService.GetBlockedAtAsync(companyId) == null)
            return null;

        var userId = context.HttpContext.User.GetUserId();
        var access = await _accessPolicy.GetContextAsync(companyId, userId);
        if (!access.IsActive)
            return null;

        var exception = new CompanyBlockedException(access.IsOwner);
        return new ObjectResult(ControllerErrorExtensions.ToErrorResult(exception))
        {
            StatusCode = ControllerErrorExtensions.StatusCodeFor(exception)
        };
    }

    public static bool IsAllowed(Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor descriptor) =>
        descriptor is ControllerActionDescriptor action
        && action.MethodInfo.GetCustomAttributes(typeof(AllowWhenCompanyBlockedAttribute), inherit: true).Length > 0;
}
