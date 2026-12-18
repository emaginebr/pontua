using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pontua.API.Extensions;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.DTO;
using Pontua.DTO.Justifications;
using Pontua.DTO.Punches;

namespace Pontua.API.Controllers;

/// <summary>
/// Justificativas de dia (012): dispensa, feriado e justificativa médica. Um dia com justificativa aprovada tem
/// previsto zerado e deixa de ser falta/incompleto; um pedido aguardando aparece como pendência no painel.
/// </summary>
[ApiController]
[Route("api/companies/{companyId:long}")]
[Authorize]
[Produces("application/json")]
public class JustificationsController : ControllerBase
{
    private readonly IDayJustificationService _justificationService;

    public JustificationsController(IDayJustificationService justificationService)
    {
        _justificationService = justificationService;
    }

    /// <summary>
    /// O próprio membro pede a justificativa de um dia seu (FR-003). Nasce <c>pending</c> e aguarda a análise do
    /// responsável ou de um gerente da equipe; para o responsável pela empresa nasce <c>approved</c>.
    /// </summary>
    /// <param name="companyId">Empresa.</param>
    /// <param name="info"><c>date</c> (dia local), <c>type</c> (<c>dayOff</c>, <c>holiday</c>, <c>medical</c>) e <c>note</c> opcional (até 500).</param>
    /// <response code="201">Justificativa registrada.</response>
    /// <response code="400">Tipo inválido, observação com mais de 500 caracteres, data fora do vínculo ou dia que não é de trabalho.</response>
    /// <response code="404">Empresa sem vínculo ativo.</response>
    /// <response code="409">Já existe justificativa aguardando ou aprovada para o dia.</response>
    [HttpPost("justifications/me")]
    [ProducesResponseType(typeof(DayJustificationInfo), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateForSelf(long companyId, [FromBody] DayJustificationInsertInfo info)
    {
        try
        {
            var result = await _justificationService.CreateForSelfAsync(companyId, User.GetUserId(), info);
            return StatusCode(StatusCodes.Status201Created, result);
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>
    /// O responsável (ou gerente de uma equipe de que o membro é colaborador) justifica um dia do membro (FR-002).
    /// Nasce <c>approved</c>.
    /// </summary>
    /// <param name="companyId">Empresa.</param>
    /// <param name="memberId">Membro justificado.</param>
    /// <param name="info"><c>date</c> (dia local), <c>type</c> (<c>dayOff</c>, <c>holiday</c>, <c>medical</c>) e <c>note</c> opcional (até 500).</param>
    /// <response code="201">Justificativa registrada e aprovada.</response>
    /// <response code="400">Tipo inválido, observação com mais de 500 caracteres, data fora do vínculo ou dia que não é de trabalho.</response>
    /// <response code="403">Não supervisiona o membro, ou gerente justificando o próprio dia.</response>
    /// <response code="404">Membro inexistente ou empresa sem vínculo ativo.</response>
    /// <response code="409">Já existe justificativa aguardando ou aprovada para o dia.</response>
    [HttpPost("members/{memberId:long}/justifications")]
    [ProducesResponseType(typeof(DayJustificationInfo), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateForMember(long companyId, long memberId, [FromBody] DayJustificationInsertInfo info)
    {
        try
        {
            var result = await _justificationService.CreateForMemberAsync(companyId, User.GetUserId(), memberId, info);
            return StatusCode(StatusCodes.Status201Created, result);
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Aprova um pedido de justificativa aguardando (FR-006), com observação opcional em <c>note</c>.</summary>
    /// <response code="200">Justificativa aprovada.</response>
    /// <response code="400">Observação com mais de 500 caracteres.</response>
    /// <response code="403">Gerente analisando o próprio pedido ou de membro fora das suas equipes.</response>
    /// <response code="404">Justificativa inexistente ou empresa sem vínculo ativo.</response>
    /// <response code="409">A justificativa já foi decidida (inclusive por outra pessoa ao mesmo tempo).</response>
    [HttpPost("justifications/{justificationId:long}/approve")]
    [ProducesResponseType(typeof(DayJustificationInfo), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Approve(long companyId, long justificationId, [FromBody] ReviewInsertInfo? info)
    {
        try
        {
            return Ok(await _justificationService.ApproveAsync(companyId, User.GetUserId(), justificationId, info));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Recusa um pedido de justificativa aguardando (FR-006), com motivo opcional em <c>note</c>.</summary>
    /// <response code="200">Justificativa recusada; o dia volta à situação calculada.</response>
    /// <response code="400">Observação com mais de 500 caracteres.</response>
    /// <response code="403">Gerente analisando o próprio pedido ou de membro fora das suas equipes.</response>
    /// <response code="404">Justificativa inexistente ou empresa sem vínculo ativo.</response>
    /// <response code="409">A justificativa já foi decidida (inclusive por outra pessoa ao mesmo tempo).</response>
    [HttpPost("justifications/{justificationId:long}/reject")]
    [ProducesResponseType(typeof(DayJustificationInfo), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Reject(long companyId, long justificationId, [FromBody] ReviewInsertInfo? info)
    {
        try
        {
            return Ok(await _justificationService.RejectAsync(companyId, User.GetUserId(), justificationId, info));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>
    /// Cancela ou remove uma justificativa (FR-008): o autor cancela o próprio pedido aguardando; quem supervisiona o
    /// membro remove um pedido aguardando ou uma justificativa aprovada. Vira <c>cancelled</c> e o dia volta à
    /// situação calculada.
    /// </summary>
    /// <response code="200">Justificativa cancelada.</response>
    /// <response code="403">Sem permissão para remover a justificativa.</response>
    /// <response code="404">Justificativa inexistente ou empresa sem vínculo ativo.</response>
    /// <response code="409">A justificativa já foi recusada ou removida.</response>
    [HttpDelete("justifications/{justificationId:long}")]
    [ProducesResponseType(typeof(DayJustificationInfo), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Remove(long companyId, long justificationId)
    {
        try
        {
            return Ok(await _justificationService.RemoveAsync(companyId, User.GetUserId(), justificationId));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }
}
