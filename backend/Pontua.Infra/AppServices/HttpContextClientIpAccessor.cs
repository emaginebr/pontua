using Microsoft.AspNetCore.Http;
using Pontua.Infra.Interfaces.AppServices;

namespace Pontua.Infra.AppServices;

/// <summary>
/// <see cref="IClientIpAccessor"/> sobre o <see cref="IHttpContextAccessor"/> (008, R-01):
/// <c>HttpContext.Connection.RemoteIpAddress</c>, já reescrito pelo <c>UseForwardedHeaders</c> (Startup, 007 R-07).
/// IPv4 mapeado em IPv6 sai como IPv4.
/// </summary>
public class HttpContextClientIpAccessor : IClientIpAccessor
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpContextClientIpAccessor(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public string? GetRemoteIp()
    {
        var address = _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress;
        if (address == null)
            return null;
        return (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).ToString();
    }
}
