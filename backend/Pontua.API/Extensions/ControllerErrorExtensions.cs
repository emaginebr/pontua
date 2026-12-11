using Pontua.Domain.Exceptions;
using Pontua.DTO;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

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

    /// <summary>Mensagem fixa do 500 nas rotas de pagamento (008, Complexity Tracking › Princípio VII).</summary>
    public const string PAYMENT_SERVER_ERROR_MESSAGE = "Não foi possível concluir o pagamento agora. Tente de novo em instantes.";

    /// <summary>
    /// 500 das rotas de pagamento (008, FR-016/FR-018): a mensagem da exceção pode carregar texto do provedor ou trechos
    /// de dados de cartão, então nunca é devolvida nem logada — o log leva só o tipo e a pilha; a resposta, a mensagem fixa.
    /// </summary>
    public static ObjectResult PaymentServerError(this ControllerBase controller, Exception exception)
    {
        var logger = controller.HttpContext?.RequestServices?.GetService<ILoggerFactory>()?.CreateLogger("Pontua.API.Payments");
        logger?.LogError("Falha inesperada em rota de pagamento ({ExceptionType}) em {Route}.{NewLine}{StackTrace}",
            exception.GetType().FullName, controller.ControllerContext?.ActionDescriptor?.DisplayName,
            Environment.NewLine, exception.StackTrace);
        return controller.StatusCode(StatusCodes.Status500InternalServerError, new ErrorResult
        {
            Sucesso = false,
            Mensagem = PAYMENT_SERVER_ERROR_MESSAGE
        });
    }

    public static int StatusCodeFor(DomainException exception) => exception switch
    {
        // 008: pagamento desligado ou provedor fora do ar → 503 payment_unavailable; cartão recusado → 402 payment_refused.
        PaymentUnavailableException => StatusCodes.Status503ServiceUnavailable,
        PaymentRefusedException => StatusCodes.Status402PaymentRequired,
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
        // 004 (R-07), 005 e 008: recusas com código legível pelo app (plan_*, company_blocked, billing_profile_required,
        // payment_unavailable, payment_refused, card_invalid, payer_invalid, saved_card_unavailable, payment_pending,
        // payment_not_payable) e, no downgrade bloqueado, o gap.
        Codigo = (exception as ICodedException)?.Code,
        // 008: a cobrança recusada (402) ou a pendente (409).
        Dados = (exception as IDataException)?.ErrorData,
        Gap = (exception as PlanLimitException)?.Gap,
        // 007: retryAfterSeconds (429) e attemptsLeft (código de verificação incorreto).
        RetryAfterSeconds = (exception as TooManyRequestsException)?.RetryAfterSeconds,
        AttemptsLeft = (exception as VerificationCodeException)?.AttemptsLeft
    };
}
