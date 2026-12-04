using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.DTO.Settings;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Pontua.Domain.Services;

/// <summary>
/// Emite o JWT HMAC-SHA256 do Pontua (R-02, Princípio VI) com <c>sub</c> = userId. 007: <c>sv</c> = versão de sessão
/// (R-06) e, só para contas com validação exigida, <c>email_verified</c> = <c>true|false</c> (R-05) — contas sem
/// exigência não levam a claim.
/// </summary>
public class TokenService : ITokenService
{
    /// <summary>Versão de sessão (<c>users.session_version</c>); token com versão antiga → 401.</summary>
    public const string CLAIM_SESSION_VERSION = "sv";

    /// <summary>Presente só quando a validação é exigida; <c>false</c> restringe o acesso a <c>api/auth/*</c>.</summary>
    public const string CLAIM_EMAIL_VERIFIED = "email_verified";

    /// <summary>Tokens emitidos antes da 007 não têm <c>sv</c>: valem como a versão inicial.</summary>
    public const int DEFAULT_SESSION_VERSION = 1;

    private readonly JwtSettings _settings;
    private readonly IClock _clock;

    public TokenService(IOptions<JwtSettings> settings, IClock clock)
    {
        _settings = settings.Value;
        _clock = clock;
    }

    public (string Token, DateTime ExpiresAt) Generate(User user)
    {
        var now = _clock.UtcNow;
        var expiresAt = now.AddHours(_settings.ExpirationHours);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.UserId.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new("name", user.Name),
            new(CLAIM_SESSION_VERSION, user.SessionVersion.ToString(), ClaimValueTypes.Integer32)
        };
        if (user.EmailVerificationRequired)
            claims.Add(new Claim(CLAIM_EMAIL_VERIFIED, user.EmailVerifiedAt != null ? "true" : "false", ClaimValueTypes.Boolean));

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_settings.Secret));
        var token = new JwtSecurityToken(
            issuer: _settings.Issuer,
            audience: _settings.Audience,
            claims: claims,
            notBefore: now,
            expires: expiresAt,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return (new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
    }

    /// <summary>Versão de sessão do token (claim <c>sv</c>); ausente → <see cref="DEFAULT_SESSION_VERSION"/>; inválida → nula.</summary>
    public static int? ReadSessionVersion(ClaimsPrincipal principal)
    {
        var value = principal.FindFirst(CLAIM_SESSION_VERSION)?.Value;
        if (value == null)
            return DEFAULT_SESSION_VERSION;
        return int.TryParse(value, out var version) ? version : null;
    }

    /// <summary>O token restringe o acesso até validar o email (claim <c>email_verified=false</c>).</summary>
    public static bool IsEmailVerificationPending(ClaimsPrincipal principal) =>
        string.Equals(principal.FindFirst(CLAIM_EMAIL_VERIFIED)?.Value, "false", StringComparison.OrdinalIgnoreCase);
}
