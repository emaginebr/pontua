using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pontua.API.Extensions;
using Pontua.API.Filters;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.DTO;
using Pontua.DTO.Billing;
using Pontua.DTO.Plans;

namespace Pontua.API.Controllers;

/// <summary>
/// Plano de assinatura da empresa (004/005): catálogo, assinatura e uso para qualquer membro ativo; troca de plano,
/// cancelamento da troca agendada e histórico só para o responsável. <c>paymentMode</c> indica o modo do pagamento
/// (<c>simulated</c>, <c>sandbox</c>, <c>production</c> ou <c>disabled</c>). Erros inesperados devolvem 500 com mensagem
/// fixa (008).
/// </summary>
[ApiController]
[Route("api/companies/{companyId:long}/plan")]
[Authorize]
[Produces("application/json")]
public class PlanController : ControllerBase
{
    private readonly ISubscriptionService _subscriptionService;
    private readonly IPaymentEventService _paymentEventService;

    public PlanController(ISubscriptionService subscriptionService, IPaymentEventService paymentEventService)
    {
        _subscriptionService = subscriptionService;
        _paymentEventService = paymentEventService;
    }

    /// <summary>
    /// Catálogo dos 4 planos, assinatura vigente (datas no fuso da empresa), uso, limites efetivos (mínimo com a troca
    /// agendada; nulo = ilimitado), limite excedido e se o usuário pode trocar o plano (<c>canManage</c>). Para o
    /// responsável: cobrança aberta (<c>pendingPayment</c>, reconciliada com o provedor se a última consulta passou de
    /// 30 s) e <c>billingProfileComplete</c>.
    /// </summary>
    /// <response code="404">Empresa inexistente ou sem vínculo ativo.</response>
    [HttpGet]
    [ProducesResponseType(typeof(PlanOverview), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Get(long companyId)
    {
        try
        {
            var userId = User.GetUserId();
            var overview = await _subscriptionService.GetOverviewAsync(companyId, userId);
            // R-05: a leitura do responsável reconcilia as cobranças abertas e, perto do fim da vigência, procura a
            // renovação gerada pelo provedor (aviso perdido, ambiente local sem webhook).
            if (overview.CanManage && await _paymentEventService.ReconcileOpenPaymentsAsync(companyId))
                overview = await _subscriptionService.GetOverviewAsync(companyId, userId);
            return Ok(overview);
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return this.PaymentServerError(ex); }
    }

    /// <summary>
    /// Troca de plano. Plano maior (ou mesmo plano de mensal para anual) cobra pelo bloco <c>payment</c>
    /// (<c>PaymentInsertInfo</c>; <c>paymentMethod</c> segue aceito como atalho para PIX/boleto): PIX/boleto respondem
    /// <c>202</c> com <c>result = pending</c> e a cobrança com PIX/boleto prontos (o plano muda na confirmação); cartão
    /// aprovado na hora vale já (<c>200</c>, <c>result = applied</c>), em análise responde <c>202</c>. Plano menor (ou
    /// anual para mensal): agendado para o fim do período se a empresa cabe no destino (<c>result = scheduled</c>).
    /// </summary>
    /// <response code="202">Aguardando pagamento (<c>result = pending</c>).</response>
    /// <response code="400">Plano, periodicidade ou meio inválidos/ausentes, "Este já é o seu plano." (campo <c>plan</c>), <c>payer_invalid</c>, <c>card_invalid</c> ou <c>saved_card_unavailable</c>.</response>
    /// <response code="402"><c>payment_refused</c>: cartão recusado (<c>dados</c>: a tentativa recusada); o plano não mudou.</response>
    /// <response code="403">Não é o responsável.</response>
    /// <response code="409"><c>payment_pending</c> (mesma tentativa já aguardando, em <c>dados</c>) ou o plano mudou enquanto a cobrança era criada.</response>
    /// <response code="422"><c>billing_profile_required</c> ou <c>plan_downgrade_blocked</c> (com <c>gap</c>).</response>
    /// <response code="503"><c>payment_unavailable</c>: pagamento desligado ou indisponível; nada mudou.</response>
    [HttpPost("change")]
    [SensitivePayload]
    [AllowWhenCompanyBlocked]
    [ProducesResponseType(typeof(PaymentCheckoutResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(PaymentCheckoutResult), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status402PaymentRequired)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Change(long companyId, [FromBody] PlanChangeInsertInfo info)
    {
        try
        {
            var result = await _subscriptionService.ChangeAsync(companyId, User.GetUserId(), info);
            return result.Result == PlanCodes.RESULT_PENDING ? StatusCode(StatusCodes.Status202Accepted, result) : Ok(result);
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return this.PaymentServerError(ex); }
    }

    /// <summary>Cancela a troca agendada; sem agendamento não faz nada (idempotente).</summary>
    /// <response code="204">Cancelada (ou não havia troca agendada).</response>
    /// <response code="403">Não é o responsável.</response>
    [HttpPost("scheduled-change/cancel")]
    [AllowWhenCompanyBlocked]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> CancelScheduledChange(long companyId)
    {
        try
        {
            await _subscriptionService.CancelScheduledAsync(companyId, User.GetUserId());
            return NoContent();
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return this.PaymentServerError(ex); }
    }

    /// <summary>
    /// Troca o meio de pagamento das próximas renovações — corpo <c>PaymentInsertInfo</c> (<c>method</c>: <c>pix</c>,
    /// <c>boleto</c> ou <c>creditCard</c>; <c>paymentMethod</c> segue aceito). PIX/boleto também mudam as renovações
    /// pendentes; com <c>creditCard</c> troca o cartão das renovações. Permitido com a empresa bloqueada.
    /// </summary>
    /// <response code="204">Alterado.</response>
    /// <response code="400">Meio ausente ou inválido, dados do cartão inválidos ou <c>card_invalid</c>.</response>
    /// <response code="402"><c>payment_refused</c>: cartão recusado.</response>
    /// <response code="403">Não é o responsável.</response>
    /// <response code="422">Empresa no plano Grátis (ou sem assinatura no serviço de pagamento).</response>
    /// <response code="503"><c>payment_unavailable</c>: pagamento desligado ou indisponível; nada mudou.</response>
    [HttpPut("payment-method")]
    [SensitivePayload]
    [AllowWhenCompanyBlocked]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status402PaymentRequired)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ChangePaymentMethod(long companyId, [FromBody] PaymentMethodInsertInfo info)
    {
        try
        {
            await _subscriptionService.ChangePaymentMethodAsync(companyId, User.GetUserId(), info);
            return NoContent();
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return this.PaymentServerError(ex); }
    }

    /// <summary>
    /// Prévia da troca: preço cheio, crédito proporcional dos dias não usados, total (com o mínimo por cobrança), quando
    /// vale e a próxima cobrança. Só informativa — a troca recalcula no servidor.
    /// </summary>
    /// <param name="companyId">Empresa.</param>
    /// <param name="plan"><c>free</c>, <c>team</c> ou <c>business</c>.</param>
    /// <param name="billingPeriod"><c>monthly</c> ou <c>yearly</c> (ignorado no Grátis).</param>
    /// <response code="400">Plano ou periodicidade inválidos, ou igual ao atual.</response>
    /// <response code="403">Não é o responsável.</response>
    [HttpGet("preview")]
    [ProducesResponseType(typeof(PlanPreviewInfo), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Preview(long companyId, [FromQuery] string? plan, [FromQuery] string? billingPeriod)
    {
        try
        {
            return Ok(await _subscriptionService.PreviewAsync(companyId, User.GetUserId(), plan, billingPeriod));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return this.PaymentServerError(ex); }
    }

    /// <summary>Histórico de trocas de plano, mais recentes primeiro (máximo 50).</summary>
    /// <response code="403">Não é o responsável.</response>
    [HttpGet("history")]
    [ProducesResponseType(typeof(List<PlanChangeInfo>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> History(long companyId)
    {
        try
        {
            return Ok(await _subscriptionService.ListHistoryAsync(companyId, User.GetUserId()));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return this.PaymentServerError(ex); }
    }
}
