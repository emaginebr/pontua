using System.Net;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.RateLimiting;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Pontua.Application.RateLimiting;

namespace Pontua.Tests.API;

/// <summary>Limites contra abuso (007, R-07 / T010): auth-anon por IP (10/min) e auth-verify por usuário (20/10 min).</summary>
public class RateLimitPolicyTests
{
    private static HttpContext Request(string ip, string? userId = null)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(ip);
        if (userId != null)
            context.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("sub", userId) }, "Bearer"));
        return context;
    }

    private static int Acquire(IRateLimiterPolicy<string> policy, HttpContext context, int times, Dictionary<string, RateLimiter> limiters)
    {
        var partition = policy.GetPartition(context);
        if (!limiters.TryGetValue(partition.PartitionKey, out var limiter))
            limiters[partition.PartitionKey] = limiter = partition.Factory(partition.PartitionKey);
        var granted = 0;
        for (var i = 0; i < times; i++)
            if (limiter.AttemptAcquire().IsAcquired)
                granted++;
        return granted;
    }

    [Fact]
    public void AuthAnon_ShouldAllowTenPerMinutePerIp()
    {
        var policy = new AuthAnonRateLimitPolicy();
        var limiters = new Dictionary<string, RateLimiter>();

        Acquire(policy, Request("203.0.113.5"), 11, limiters).Should().Be(10);
        Acquire(policy, Request("203.0.113.6"), 1, limiters).Should().Be(1, "outro IP tem a própria janela");
        AuthAnonRateLimitPolicy.WINDOW.Should().Be(TimeSpan.FromMinutes(1));
    }

    [Fact]
    public void AuthVerify_ShouldPartitionByUser_AndAllowTwentyPerTenMinutes()
    {
        var policy = new AuthVerifyRateLimitPolicy();
        var limiters = new Dictionary<string, RateLimiter>();

        Acquire(policy, Request("203.0.113.5", "42"), 21, limiters).Should().Be(20);
        Acquire(policy, Request("203.0.113.9", "42"), 1, limiters).Should().Be(0, "o limite é da conta, não do IP");
        Acquire(policy, Request("203.0.113.5", "43"), 1, limiters).Should().Be(1);
        AuthVerifyRateLimitPolicy.WINDOW.Should().Be(TimeSpan.FromMinutes(10));
    }

    [Fact]
    public async Task OnRejected_ShouldAnswer429WithCodeAndRetryAfter()
    {
        var http = Request("203.0.113.5");
        http.Response.Body = new MemoryStream();
        var limiter = new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions
        {
            PermitLimit = 1, Window = TimeSpan.FromSeconds(30), QueueLimit = 0, AutoReplenishment = false
        });
        limiter.AttemptAcquire();
        using var lease = limiter.AttemptAcquire();

        await RateLimitPolicies.OnRejectedAsync(new OnRejectedContext { HttpContext = http, Lease = lease }, CancellationToken.None);

        http.Response.StatusCode.Should().Be(429);
        http.Response.Headers.RetryAfter.ToString().Should().Be("30");
        http.Response.Body.Position = 0;
        using var json = await JsonDocument.ParseAsync(http.Response.Body);
        json.RootElement.GetProperty("codigo").GetString().Should().Be("rate_limited");
        json.RootElement.GetProperty("retryAfterSeconds").GetInt32().Should().Be(30);
        json.RootElement.GetProperty("sucesso").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public void AuthController_RegisterAndLogin_ShouldUseTheAnonPolicy()
    {
        var controller = typeof(Pontua.API.Controllers.AuthController);
        foreach (var action in new[] { "Register", "Login" })
            controller.GetMethod(action)!.GetCustomAttributes(typeof(EnableRateLimitingAttribute), false)
                .Cast<EnableRateLimitingAttribute>().Single().PolicyName.Should().Be(RateLimitPolicies.AUTH_ANON);
    }
}
