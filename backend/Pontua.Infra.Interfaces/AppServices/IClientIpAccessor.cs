namespace Pontua.Infra.Interfaces.AppServices;

/// <summary>
/// IP do comprador para as operações com cartão (008, R-01: <c>remoteIp</c> obrigatório no provedor). Lido da conexão
/// depois do <c>UseForwardedHeaders</c> (IP real atrás do ingress e do túnel). Nunca usado fora do pagamento.
/// </summary>
public interface IClientIpAccessor
{
    /// <summary>IP do cliente da requisição atual ou nulo fora de uma requisição HTTP.</summary>
    string? GetRemoteIp();
}
