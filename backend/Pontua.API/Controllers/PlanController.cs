using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pontua.API.Extensions;
using Pontua.API.Filters;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.DTO;
using Pontua.DTO.Plans;

namespace Pontua.API.Controllers;

/// <summary>
/// Plano de assinatura da empresa (004/005): catálogo, assinatura e uso para qualquer membro ativo; troca de plano,
/// cancelamento da troca agendada e histórico só para o responsável. <c>paymentMode</c> indica o provedor
/// (<c>simulated</c>, <c>sandbox</c> ou <c>production</c>).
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
            // renovação gerada pelo Asaas (aviso perdido, ambiente local sem webhook).
            if (overview.CanManage && await _paymentEventService.ReconcileOpenPaymentsAsync(companyId))
                overview = await _subscriptionService.GetOverviewAsync(companyId, userId);
            return Ok(overview);
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>
    /// Troca de plano. Plano maior (ou mesmo plano de mensal para anual): com o provedor real cria a cobrança no Asaas e
    /// responde <c>202</c> com <c>result = pending</c> e <c>payment</c> (o plano muda na confirmação); com o simulado
    /// vale já (<c>200</c>, <c>result = applied</c>). Plano menor (ou anual para mensal): agendado para o fim do período
    /// se a empresa cabe no destino (<c>result = scheduled</c>). <c>paymentMethod</c> (<c>pix</c>, <c>boleto</c>,
    /// <c>creditCard</c>) é obrigatório na troca imediata com o provedor real.
    /// </summary>
    /// <response code="202">Aguardando pagamento (<c>result = pending</c>).</response>
    /// <response code="400">Plano, periodicidade ou meio inválidos/ausentes, "Este já é o seu plano." (campo <c>plan</c>) ou dado recusado pelo Asaas.</response>
    /// <response code="403">Não é o responsável.</response>
    /// <response code="409">O plano mudou enquanto a cobrança era criada (tente de novo).</response>
    /// <response code="422"><c>payment_declined</c>, <c>billing_profile_required</c> ou <c>plan_downgrade_blocked</c> (com <c>gap</c>).</response>
    /// <response code="503"><c>payment_gateway_unavailable</c>: nada mudou.</response>
    [HttpPost("change")]
    [AllowWhenCompanyBlocked]
    [ProducesResponseType(typeof(PlanChangeResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(PlanChangeResult), StatusCodes.Status202Accepted)]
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
        catch (Exception ex) { return StatusCode(500, ex.Message); }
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
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>
    /// Troca o meio de pagamento das próximas renovações (e das renovações pendentes/vencidas) — <c>pix</c>,
    /// <c>boleto</c> ou <c>creditCard</c>. Permitido com a empresa bloqueada.
    /// </summary>
    /// <response code="204">Alterado.</response>
    /// <response code="400">Meio ausente ou inválido (campo <c>paymentMethod</c>).</response>
    /// <response code="403">Não é o responsável.</response>
    /// <response code="422">Empresa no plano Grátis.</response>
    /// <response code="503"><c>payment_gateway_unavailable</c>: nada mudou.</response>
    [HttpPut("payment-method")]
    [AllowWhenCompanyBlocked]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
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
        catch (Exception ex) { return StatusCode(500, ex.Message); }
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
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }
}
