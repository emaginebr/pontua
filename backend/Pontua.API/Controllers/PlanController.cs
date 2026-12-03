using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pontua.API.Extensions;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.DTO;
using Pontua.DTO.Plans;

namespace Pontua.API.Controllers;

/// <summary>
/// Plano de assinatura da empresa (feature 004): catálogo, assinatura e uso para qualquer membro ativo; troca de plano,
/// cancelamento da troca agendada e histórico só para o responsável. O pagamento é simulado (<c>paymentMode</c>).
/// </summary>
[ApiController]
[Route("api/companies/{companyId:long}/plan")]
[Authorize]
[Produces("application/json")]
public class PlanController : ControllerBase
{
    private readonly ISubscriptionService _subscriptionService;

    public PlanController(ISubscriptionService subscriptionService)
    {
        _subscriptionService = subscriptionService;
    }

    /// <summary>
    /// Catálogo dos 4 planos, assinatura vigente (datas no fuso da empresa), uso, limites efetivos (mínimo com a troca
    /// agendada; nulo = ilimitado), limite excedido e se o usuário pode trocar o plano (<c>canManage</c>).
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
            return Ok(await _subscriptionService.GetOverviewAsync(companyId, User.GetUserId()));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>
    /// Troca de plano. Plano maior (ou mesmo plano de mensal para anual): pagamento simulado e vale já
    /// (<c>result = applied</c>). Plano menor (ou anual para mensal): agendado para o fim do período se a empresa cabe no
    /// destino (<c>result = scheduled</c>).
    /// </summary>
    /// <response code="400">Plano ou periodicidade inválidos, ou "Este já é o seu plano." (campo <c>plan</c>).</response>
    /// <response code="403">Não é o responsável.</response>
    /// <response code="422"><c>payment_declined</c> ou <c>plan_downgrade_blocked</c> (com <c>gap</c>).</response>
    [HttpPost("change")]
    [ProducesResponseType(typeof(PlanChangeResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Change(long companyId, [FromBody] PlanChangeInsertInfo info)
    {
        try
        {
            return Ok(await _subscriptionService.ChangeAsync(companyId, User.GetUserId(), info));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Cancela a troca agendada; sem agendamento não faz nada (idempotente).</summary>
    /// <response code="204">Cancelada (ou não havia troca agendada).</response>
    /// <response code="403">Não é o responsável.</response>
    [HttpPost("scheduled-change/cancel")]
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
