using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pontua.Domain.Interfaces;
using Pontua.Infra.Interfaces.AppServices;

namespace Pontua.API.Controllers;

/// <summary>
/// Avisos do provedor de pagamento (008, contracts/api.md › Avisos de pagamento). Público — o provedor não tem o JWT — e
/// autenticado pelo token do header do provedor (<see cref="IPaymentWebhookAppService"/>, tempo constante) <b>antes</b>
/// de ler o corpo: ausente, errado ou não configurado → 401 sem corpo. Autenticado → <b>sempre</b>
/// <c>200 { "received": true }</c> (inválido, repetido, ignorado, desconhecido ou com erro registrado): respostas não-2xx
/// repetidas pausam a fila do provedor. O ponto único relê a cobrança no provedor. O corpo não é gravado nem logado.
/// </summary>
[ApiController]
[Route("api/webhooks/payments")]
[AllowAnonymous]
[Produces("application/json")]
public class PaymentWebhookController : ControllerBase
{
    /// <summary>Corpo máximo do aviso (256 KB); maior → ignorado.</summary>
    public const int MAX_BODY_BYTES = 256 * 1024;

    private readonly IPaymentEventService _paymentEventService;
    private readonly IPaymentWebhookAppService _webhook;
    private readonly ILogger<PaymentWebhookController> _logger;

    public PaymentWebhookController(IPaymentEventService paymentEventService, IPaymentWebhookAppService webhook,
        ILogger<PaymentWebhookController> logger)
    {
        _paymentEventService = paymentEventService;
        _webhook = webhook;
        _logger = logger;
    }

    /// <summary>Recebe um aviso de cobrança.</summary>
    /// <response code="200"><c>{ "received": true }</c> para todo aviso autenticado.</response>
    /// <response code="401">Token ausente ou diferente; nada lido nem processado.</response>
    [HttpPost]
    [RequestSizeLimit(MAX_BODY_BYTES + 1024)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Receive(CancellationToken cancellationToken)
    {
        if (!_webhook.IsAuthentic(Request.Headers[_webhook.TokenHeaderName].ToString()))
            return Unauthorized();

        try
        {
            var body = await ReadBodyAsync(cancellationToken);
            var info = body == null ? null : _webhook.Parse(body);
            if (info == null)
            {
                _logger.LogWarning("Aviso de pagamento com corpo inválido ou grande demais: ignorado.");
                return Received();
            }

            await _paymentEventService.HandleWebhookAsync(info);
        }
        catch (Exception ex)
        {
            // O serviço já registra e não lança; aqui só sobra leitura interrompida ou falha de infraestrutura.
            _logger.LogError("Aviso de pagamento não processado ({ExceptionType}); a conciliação aplica depois.", ex.GetType().Name);
        }

        return Received();
    }

    private OkObjectResult Received() => Ok(new { received = true });

    /// <summary>Lê no máximo <see cref="MAX_BODY_BYTES"/>; maior → <c>null</c>.</summary>
    private async Task<byte[]?> ReadBodyAsync(CancellationToken cancellationToken)
    {
        if (Request.ContentLength > MAX_BODY_BYTES)
            return null;
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await Request.Body.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > MAX_BODY_BYTES)
                return null;
            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
