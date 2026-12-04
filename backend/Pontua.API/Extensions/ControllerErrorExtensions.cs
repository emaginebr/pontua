using Pontua.Domain.Exceptions;
using Pontua.DTO;
using Microsoft.AspNetCore.Mvc;

namespace Pontua.API.Extensions;

/// <summary>
/// Mapeamento padrão das exceções de domínio para o envelope <c>{ sucesso, mensagem, erros }</c> (R-15).
/// Uso em todo controller (Princípio VII):
/// <code>
/// try { ... }
/// catch (DomainException ex) { return this.DomainError(ex); }
/// catch (Exception ex) { return StatusCode(500, ex.Message); }
/// </code>
/// </summary>
public static class ControllerErrorExtensions
{
    public static ObjectResult DomainError(this ControllerBase controller, DomainException exception)
    {
        var status = StatusCodeFor(exception);
        // 007: 429 de limite de domínio também leva o header Retry-After (como o rate limiter).
        if (exception is TooManyRequestsException tooMany && controller.HttpContext?.Response is { } response)
            response.Headers.RetryAfter = tooMany.RetryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return controller.StatusCode(status, ToErrorResult(exception));
    }

    public static int StatusCodeFor(DomainException exception) => exception switch
    {
        // 005: Asaas indisponível → 503 com codigo payment_gateway_unavailable.
        PaymentGatewayException => StatusCodes.Status503ServiceUnavailable,
        // 007: provedor de email fora do ar (código não enviado) e limites de reenvio contados no banco.
        EmailUnavailableException => StatusCodes.Status503ServiceUnavailable,
        TooManyRequestsException => StatusCodes.Status429TooManyRequests,
        ValidationException => StatusCodes.Status400BadRequest,
        UnauthorizedException => StatusCodes.Status401Unauthorized,
        ForbiddenException => StatusCodes.Status403Forbidden,
        NotFoundException => StatusCodes.Status404NotFound,
        ConflictException => StatusCodes.Status409Conflict,
        BusinessRuleException => StatusCodes.Status422UnprocessableEntity,
        _ => StatusCodes.Status400BadRequest
    };

    public static ErrorResult ToErrorResult(DomainException exception) => new()
    {
        Sucesso = false,
        Mensagem = exception.Message,
        Erros = exception.Errors
            .Select(e => new ErrorItem { Campo = e.Field, Mensagem = e.Message })
            .ToList(),
        // 004 (R-07) e 005: recusas com código legível pelo app (plan_*, payment_declined, company_blocked,
        // billing_profile_required, payment_gateway_unavailable) e, no downgrade bloqueado, o gap.
        Codigo = (exception as ICodedException)?.Code,
        Gap = (exception as PlanLimitException)?.Gap,
        // 007: retryAfterSeconds (429) e attemptsLeft (código de verificação incorreto).
        RetryAfterSeconds = (exception as TooManyRequestsException)?.RetryAfterSeconds,
        AttemptsLeft = (exception as VerificationCodeException)?.AttemptsLeft
    };
}
