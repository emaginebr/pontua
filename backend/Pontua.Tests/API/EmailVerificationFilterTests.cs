using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Moq;
using Pontua.API.Filters;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.DTO;
using Pontua.DTO.Settings;

namespace Pontua.Tests.API;

/// <summary>
/// Bloqueio por email não validado (007, R-05 / T010): a claim <c>email_verified</c> só existe para contas com a
/// exigência; com <c>false</c>, toda rota fora de <c>api/auth/*</c> → 403 <c>email_not_verified</c>.
/// </summary>
public class EmailVerificationFilterTests
{
    private const string SECRET = "unit-tests-only-secret-with-at-least-32-bytes";
    private static readonly DateTime NOW = DateTime.UtcNow;

    internal static TokenService Tokens()
    {
        var clock = new Mock<IClock>();
        clock.Setup(c => c.UtcNow).Returns(NOW);
        return new TokenService(Options.Create(new JwtSettings { Secret = SECRET }), clock.Object);
    }

    /// <summary>Valida o token como o JwtBearer do Startup (sem mapear claims) e devolve o principal.</summary>
    internal static async Task<ClaimsPrincipal> ValidateAsync(string token)
    {
        var result = await new JsonWebTokenHandler { MapInboundClaims = false }.ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = "pontua",
            ValidAudience = "pontua",
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SECRET)),
            NameClaimType = "name"
        });
        result.IsValid.Should().BeTrue();
        return new ClaimsPrincipal(result.ClaimsIdentity);
    }

    private static User NewUser(bool required, DateTime? verifiedAt, int sessionVersion = 1) => new()
    {
        UserId = 42, Name = "Ana", Email = "ana@ex.com", EmailVerificationRequired = required, EmailVerifiedAt = verifiedAt,
        SessionVersion = sessionVersion
    };

    private static AuthorizationFilterContext Context(ClaimsPrincipal user, string path, string method = "GET")
    {
        var http = new DefaultHttpContext { User = user };
        http.Request.Path = path;
        http.Request.Method = method;
        return new AuthorizationFilterContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), new List<IFilterMetadata>());
    }

    // ---------- Claims do token ----------

    [Fact]
    public async Task Token_LegacyAccount_ShouldHaveSessionVersion_AndNoEmailVerifiedClaim()
    {
        var principal = await ValidateAsync(Tokens().Generate(NewUser(required: false, verifiedAt: null, sessionVersion: 3)).Token);

        principal.FindFirst(TokenService.CLAIM_SESSION_VERSION)!.Value.Should().Be("3");
        principal.FindFirst(TokenService.CLAIM_EMAIL_VERIFIED).Should().BeNull("contas sem exigência não levam a claim");
        TokenService.IsEmailVerificationPending(principal).Should().BeFalse();
        TokenService.ReadSessionVersion(principal).Should().Be(3);
    }

    [Fact]
    public async Task Token_RequiredAndNotVerified_ShouldCarryEmailVerifiedFalse()
    {
        var principal = await ValidateAsync(Tokens().Generate(NewUser(required: true, verifiedAt: null)).Token);

        principal.FindFirst(TokenService.CLAIM_EMAIL_VERIFIED)!.Value.Should().BeEquivalentTo("false");
        TokenService.IsEmailVerificationPending(principal).Should().BeTrue();
    }

    [Fact]
    public async Task Token_RequiredAndVerified_ShouldCarryEmailVerifiedTrue()
    {
        var principal = await ValidateAsync(Tokens().Generate(NewUser(required: true, verifiedAt: NOW)).Token);

        principal.FindFirst(TokenService.CLAIM_EMAIL_VERIFIED)!.Value.Should().BeEquivalentTo("true");
        TokenService.IsEmailVerificationPending(principal).Should().BeFalse();
    }

    [Fact]
    public void Token_WithoutSessionVersion_ShouldCountAsTheInitialVersion()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("sub", "42") }, "test"));

        TokenService.ReadSessionVersion(principal).Should().Be(TokenService.DEFAULT_SESSION_VERSION);
    }

    // ---------- Filtro ----------

    [Theory]
    [InlineData("/api/companies")]
    [InlineData("/api/companies/3/punches")]
    [InlineData("/api/invitations/abc/accept")]
    [InlineData("/api/authx")]
    public async Task Pending_OutsideAuthRoutes_ShouldReturn403EmailNotVerified(string path)
    {
        var principal = await ValidateAsync(Tokens().Generate(NewUser(required: true, verifiedAt: null)).Token);
        var context = Context(principal, path);

        new EmailVerificationFilter().OnAuthorization(context);

        var result = context.Result.Should().BeOfType<ObjectResult>().Subject;
        result.StatusCode.Should().Be(403);
        var body = result.Value.Should().BeOfType<ErrorResult>().Subject;
        body.Codigo.Should().Be("email_not_verified");
        body.Mensagem.Should().Be("Valide seu email para continuar.");
        body.Sucesso.Should().BeFalse();
    }

    [Theory]
    [InlineData("/api/auth/me")]
    [InlineData("/api/auth/email-verification/send")]
    [InlineData("/api/auth/email-verification/confirm")]
    [InlineData("/API/Auth/onboarding/complete")]
    public async Task Pending_OnAuthRoutes_ShouldPass(string path)
    {
        var principal = await ValidateAsync(Tokens().Generate(NewUser(required: true, verifiedAt: null)).Token);
        var context = Context(principal, path);

        new EmailVerificationFilter().OnAuthorization(context);

        context.Result.Should().BeNull();
    }

    /// <summary>
    /// 007 (R-09 / T031): o aceite do convite passa pelo filtro — o serviço valida a conta se o email for o do convite
    /// ou devolve 403 <c>email_not_verified</c> se for outro.
    /// </summary>
    [Theory]
    [InlineData("POST", "/api/invitations/abc/accept", true)]
    [InlineData("POST", "/API/Invitations/abc/Accept", true)]
    [InlineData("GET", "/api/invitations/abc/accept", false)]
    [InlineData("POST", "/api/invitations/abc", false)]
    [InlineData("POST", "/api/invitations/abc/accept/x", false)]
    [InlineData("POST", "/api/companies/3/invitations/1/send-email", false)]
    public async Task Pending_InvitationAccept_ShouldBeLeftToTheService(string method, string path, bool passes)
    {
        var principal = await ValidateAsync(Tokens().Generate(NewUser(required: true, verifiedAt: null)).Token);
        var context = Context(principal, path, method);

        new EmailVerificationFilter().OnAuthorization(context);

        if (passes)
            context.Result.Should().BeNull();
        else
            context.Result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(403);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task NotPending_ShouldPassEverywhere(bool required, bool verified)
    {
        var principal = await ValidateAsync(Tokens().Generate(NewUser(required, verified ? NOW : null)).Token);
        var context = Context(principal, "/api/companies");

        new EmailVerificationFilter().OnAuthorization(context);

        context.Result.Should().BeNull();
    }

    [Fact]
    public void Anonymous_ShouldPass()
    {
        var context = Context(new ClaimsPrincipal(new ClaimsIdentity()), "/api/companies");

        new EmailVerificationFilter().OnAuthorization(context);

        context.Result.Should().BeNull();
    }

    [Fact]
    public void Filter_ShouldBeRegisteredGlobally()
    {
        var program = File.ReadAllText(Path.Combine(FindBackendRoot(), "Pontua.API", "Program.cs"));
        program.Should().Contain("options.Filters.Add<Pontua.API.Filters.EmailVerificationFilter>()");
    }

    internal static string FindBackendRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Pontua.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Pontua.sln não encontrado.");
    }
}
