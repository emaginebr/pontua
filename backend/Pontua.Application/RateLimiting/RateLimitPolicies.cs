using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Pontua.DTO;

namespace Pontua.Application.RateLimiting;

/// <summary>
/// Limites contra abuso nos endpoints de autenticação (007, R-07), com o rate limiter nativo do .NET 8 (sem pacote
/// novo). Uso: <c>[EnableRateLimiting(RateLimitPolicies.AUTH_ANON)]</c>. Recusa → 429 no envelope padrão com
/// <c>codigo = rate_limited</c>, <c>retryAfterSeconds</c> e header <c>Retry-After</c>.
/// </summary>
public static class RateLimitPolicies
{
    /// <summary>Por IP, janela fixa de 10 requisições/min: cadastro, login, <c>password/forgot</c>, <c>password/reset</c>.</summary>
    public const string AUTH_ANON = "auth-anon";

    /// <summary>Por usuário (ou IP sem token), 20 requisições/10 min: endpoints do código de verificação.</summary>
    public const string AUTH_VERIFY = "auth-verify";

    public const string RATE_LIMITED_CODE = "rate_limited";
    public const string RATE_LIMITED_MESSAGE = "Muitas tentativas. Aguarde um pouco e tente de novo.";

    /// <summary>Responde 429 com o envelope de erro (usado pelas políticas e como padrão do middleware).</summary>
    public static async ValueTask OnRejectedAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        int? retryAfter = null;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var delay))
        {
            retryAfter = Math.Max(1, (int)Math.Ceiling(delay.TotalSeconds));
            context.HttpContext.Response.Headers.RetryAfter = retryAfter.Value.ToString(CultureInfo.InvariantCulture);
        }

        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        await context.HttpContext.Response.WriteAsJsonAsync(new ErrorResult
        {
            Sucesso = false,
            Mensagem = RATE_LIMITED_MESSAGE,
            Codigo = RATE_LIMITED_CODE,
            RetryAfterSeconds = retryAfter
        }, cancellationToken);
    }

    /// <summary>IP do cliente (já ajustado pelo <c>ForwardedHeaders</c>); sem IP, um balde comum.</summary>
    public static string ClientIp(HttpContext context) =>
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}

/// <summary>Política <see cref="RateLimitPolicies.AUTH_ANON"/>: janela fixa por IP.</summary>
public sealed class AuthAnonRateLimitPolicy : IRateLimiterPolicy<string>
{
    public const int PERMIT_LIMIT = 10;
    public static readonly TimeSpan WINDOW = TimeSpan.FromMinutes(1);

    public Func<OnRejectedContext, CancellationToken, ValueTask>? OnRejected => RateLimitPolicies.OnRejectedAsync;

    public RateLimitPartition<string> GetPartition(HttpContext httpContext) =>
        RateLimitPartition.GetFixedWindowLimiter("ip:" + RateLimitPolicies.ClientIp(httpContext), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = PERMIT_LIMIT,
            Window = WINDOW,
            QueueLimit = 0,
            AutoReplenishment = true
        });
}

/// <summary>Política <see cref="RateLimitPolicies.AUTH_VERIFY"/>: janela fixa por usuário (claim <c>sub</c>) ou IP.</summary>
public sealed class AuthVerifyRateLimitPolicy : IRateLimiterPolicy<string>
{
    public const int PERMIT_LIMIT = 20;
    public static readonly TimeSpan WINDOW = TimeSpan.FromMinutes(10);

    public Func<OnRejectedContext, CancellationToken, ValueTask>? OnRejected => RateLimitPolicies.OnRejectedAsync;

    public RateLimitPartition<string> GetPartition(HttpContext httpContext)
    {
        var userId = httpContext.User.FindFirst("sub")?.Value;
        var key = string.IsNullOrEmpty(userId) ? "ip:" + RateLimitPolicies.ClientIp(httpContext) : "user:" + userId;
        return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = PERMIT_LIMIT,
            Window = WINDOW,
            QueueLimit = 0,
            AutoReplenishment = true
        });
    }
}
