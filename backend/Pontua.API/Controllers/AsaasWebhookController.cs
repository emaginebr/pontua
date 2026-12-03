using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Pontua.Domain.Interfaces;
using Pontua.DTO.Asaas;
using Pontua.DTO.Settings;

namespace Pontua.API.Controllers;

/// <summary>
/// Avisos do Asaas (feature 005, R-05). Público — o Asaas não tem o JWT — e autenticado pelo header
/// <c>asaas-access-token</c> (= <c>Asaas:WebhookToken</c>, comparação em tempo constante). Token ausente ou errado → 401
/// sem processar. Autenticado → sempre 200 (repetido, ignorado ou com erro de negócio registrado): respostas não-2xx
/// repetidas pausam a fila do Asaas. O corpo (dados do pagador) não é gravado nem logado.
/// </summary>
[ApiController]
[Route("api/webhooks/asaas")]
[AllowAnonymous]
[Produces("application/json")]
public class AsaasWebhookController : ControllerBase
{
    public const string TOKEN_HEADER = "asaas-access-token";

    private static readonly JsonSerializerOptions JSON_OPTIONS = new() { PropertyNameCaseInsensitive = true };

    private readonly IPaymentEventService _paymentEventService;
    private readonly AsaasSettings _settings;
    private readonly ILogger<AsaasWebhookController> _logger;

    public AsaasWebhookController(IPaymentEventService paymentEventService, IOptions<AsaasSettings> settings,
        ILogger<AsaasWebhookController> logger)
    {
        _paymentEventService = paymentEventService;
        _settings = settings.Value;
        _logger = logger;
    }

    /// <summary>Recebe um evento de cobrança (<c>{ id, event, dateCreated, payment }</c>).</summary>
    /// <response code="200"><c>{ "received": true }</c> para todo evento autenticado.</response>
    /// <response code="401">Token ausente ou diferente; nada processado.</response>
    [HttpPost]
    [Consumes("application/json")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Receive(CancellationToken cancellationToken)
    {
        // O token é conferido antes de ler o corpo: requisição sem credencial não chega ao parser.
        if (!IsAuthentic(Request.Headers[TOKEN_HEADER].ToString()))
            return Unauthorized();

        AsaasWebhookEvent? body;
        try
        {
            body = await JsonSerializer.DeserializeAsync<AsaasWebhookEvent>(Request.Body, JSON_OPTIONS, cancellationToken);
        }
        catch (JsonException)
        {
            _logger.LogWarning("Aviso do Asaas com corpo inválido: ignorado.");
            return Ok(new { received = true });
        }

        if (body == null)
            return Ok(new { received = true });

        await _paymentEventService.HandleWebhookAsync(AsaasMapping.ToWebhookInfo(body));
        return Ok(new { received = true });
    }

    /// <summary>Compara os hashes SHA-256 (tamanho fixo) em tempo constante: não vaza o tamanho nem o prefixo do token.</summary>
    private bool IsAuthentic(string? presented)
    {
        var expected = _settings.WebhookToken;
        if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(presented))
            return false;
        return CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(presented)),
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
    }
}
