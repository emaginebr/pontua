using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Pontua.API.Extensions;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Services;

namespace Pontua.API.Filters;

/// <summary>
/// Validação de email obrigatória (007, R-05): token com a claim <c>email_verified=false</c> só acessa rotas
/// <c>api/auth/*</c> (me, verificação, reenvio, troca de email, onboarding); qualquer outra → 403
/// <c>email_not_verified</c>. Sem consulta ao banco: a decisão vem só do token (após validar, a API emite token novo).
/// Tokens de contas sem exigência não têm a claim e passam direto.
/// <para>
/// Exceção (R-09): <c>POST /api/invitations/{token}/accept</c> passa — o serviço decide: email igual ao do convite
/// valida a conta; diferente → 403 <c>email_not_verified</c>.
/// </para>
/// </summary>
public sealed class EmailVerificationFilter : IAuthorizationFilter
{
    public const string ALLOWED_PATH_PREFIX = "/api/auth";

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var httpContext = context.HttpContext;
        if (httpContext.User.Identity?.IsAuthenticated != true || !TokenService.IsEmailVerificationPending(httpContext.User))
            return;
        if (IsAllowedPath(httpContext.Request.Path) || IsInvitationAccept(httpContext.Request))
            return;

        var exception = new EmailNotVerifiedException();
        context.Result = new ObjectResult(ControllerErrorExtensions.ToErrorResult(exception))
        {
            StatusCode = ControllerErrorExtensions.StatusCodeFor(exception)
        };
    }

    public static bool IsAllowedPath(Microsoft.AspNetCore.Http.PathString path) =>
        path.StartsWithSegments(ALLOWED_PATH_PREFIX, StringComparison.OrdinalIgnoreCase);

    /// <summary><c>POST /api/invitations/{token}/accept</c> (a regra do email fica no <c>InvitationService</c>).</summary>
    public static bool IsInvitationAccept(Microsoft.AspNetCore.Http.HttpRequest request)
    {
        if (!HttpMethods.IsPost(request.Method)
            || !request.Path.StartsWithSegments("/api/invitations", StringComparison.OrdinalIgnoreCase, out var rest))
            return false;
        var segments = (rest.Value ?? string.Empty).Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length == 2 && string.Equals(segments[1], "accept", StringComparison.OrdinalIgnoreCase);
    }
}
