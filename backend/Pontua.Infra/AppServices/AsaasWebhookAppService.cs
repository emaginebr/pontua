using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Pontua.DTO.Asaas;
using Pontua.DTO.Payments;
using Pontua.DTO.Settings;
using Pontua.Infra.Interfaces.AppServices;

namespace Pontua.Infra.AppServices;

/// <summary>
/// Avisos do Asaas atrás de <see cref="IPaymentWebhookAppService"/> (skill dotnet-asaas): header
/// <c>asaas-access-token</c> = <c>Asaas:WebhookToken</c> (hashes SHA-256 comparados em tempo constante, sem vazar
/// tamanho nem prefixo) e corpo <c>{ id, event, dateCreated, payment }</c> → <see cref="PaymentWebhookInfo"/>. O corpo
/// (dados do pagador) não é gravado nem logado.
/// </summary>
public class AsaasWebhookAppService : IPaymentWebhookAppService
{
    public const string TOKEN_HEADER = "asaas-access-token";

    private static readonly JsonSerializerOptions JSON_OPTIONS = new() { PropertyNameCaseInsensitive = true };

    private readonly AsaasSettings _settings;

    public AsaasWebhookAppService(IOptions<AsaasSettings> settings)
    {
        _settings = settings.Value;
    }

    public string TokenHeaderName => TOKEN_HEADER;

    public bool IsAuthentic(string? presentedToken)
    {
        var expected = _settings.WebhookToken;
        if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(presentedToken))
            return false;
        return CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(presentedToken)),
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
    }

    public PaymentWebhookInfo? Parse(ReadOnlySpan<byte> body)
    {
        if (body.IsEmpty)
            return null;
        try
        {
            var parsed = JsonSerializer.Deserialize<AsaasWebhookEvent>(body, JSON_OPTIONS);
            return parsed == null ? null : AsaasMapping.ToWebhookInfo(parsed);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
