using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pontua.API.Extensions;
using Pontua.API.Filters;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.DTO;
using Pontua.DTO.Common;
using Pontua.DTO.Companies;
using Pontua.DTO.Invitations;

namespace Pontua.API.Controllers;

/// <summary>Convites por link: gestão pelo responsável ou pelo gerente (equipes que gerencia), consulta pública e aceite.</summary>
[ApiController]
[Route("api")]
[Authorize]
[Produces("application/json")]
public class InvitationsController : ControllerBase
{
    private readonly IInvitationService _invitationService;

    public InvitationsController(IInvitationService invitationService)
    {
        _invitationService = invitationService;
    }

    /// <summary>
    /// Convites criados no período (responsável: todos; gerente: só os das equipes que gerencia), opcionalmente
    /// filtrados pela situação e pela equipe.
    /// </summary>
    /// <param name="companyId">Empresa.</param>
    /// <param name="query">Filtro de datas por <c>created_at</c>: <c>month</c> ou <c>start</c>/<c>end</c>; padrão mês corrente.</param>
    /// <param name="status"><c>active</c>, <c>expired</c> ou <c>revoked</c> (opcional).</param>
    /// <param name="teamId">Equipe do convite (opcional; gerente só com equipe que gerencia).</param>
    /// <response code="403">Membro comum, ou gerente filtrando por equipe que não gerencia.</response>
    [HttpGet("companies/{companyId:long}/invitations")]
    [ProducesResponseType(typeof(List<InvitationInfo>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> List(
        long companyId, [FromQuery] DateRangeQuery query, [FromQuery] string? status, [FromQuery] long? teamId)
    {
        try
        {
            return Ok(await _invitationService.ListAsync(companyId, User.GetUserId(), query, status, teamId));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>
    /// Gera um link de convite para o cargo e, opcionalmente, a equipe (<c>teamId</c>; obrigatório para o gerente, que
    /// só convida para equipes que gerencia); validade de 1 a 30 dias, padrão 7.
    /// </summary>
    /// <response code="201">Convite criado, com o link em <c>url</c>.</response>
    /// <response code="400">Cargo ausente, validade fora do intervalo ou gerente sem <c>teamId</c>.</response>
    /// <response code="403">Membro comum, ou gerente convidando para equipe que não gerencia.</response>
    /// <response code="404">Cargo ou equipe inexistente (ou equipe excluída).</response>
    [HttpPost("companies/{companyId:long}/invitations")]
    [ProducesResponseType(typeof(InvitationInfo), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Create(long companyId, [FromBody] InvitationInsertInfo info)
    {
        try
        {
            var invitation = await _invitationService.CreateAsync(companyId, User.GetUserId(), info);
            return StatusCode(StatusCodes.Status201Created, invitation);
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Revoga o convite (responsável: qualquer um; gerente: só os das equipes que gerencia).</summary>
    /// <response code="204">Convite revogado (ou já estava revogado).</response>
    /// <response code="403">Membro comum, ou convite fora das equipes do gerente.</response>
    [HttpPost("companies/{companyId:long}/invitations/{invitationId:long}/revoke")]
    [AllowWhenCompanyBlocked]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Revoke(long companyId, long invitationId)
    {
        try
        {
            await _invitationService.RevokeAsync(companyId, User.GetUserId(), invitationId);
            return NoContent();
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>
    /// 007 (R-09): reenvia o email do convite ao convidado (responsável: qualquer convite; gerente: só os das equipes
    /// que gerencia). No máximo um envio por minuto por convite.
    /// </summary>
    /// <response code="202">Email enfileirado; devolve o convite com <c>emailSentAt</c> atualizado.</response>
    /// <response code="403">Membro comum, ou convite fora das equipes do gerente.</response>
    /// <response code="404">Convite inexistente.</response>
    /// <response code="409"><c>invitation_without_email</c> (convite sem email) ou <c>invitation_not_active</c>
    /// (revogado, expirado ou esgotado).</response>
    /// <response code="429"><c>invitation_email_too_soon</c>, com <c>retryAfterSeconds</c>.</response>
    [HttpPost("companies/{companyId:long}/invitations/{invitationId:long}/send-email")]
    [ProducesResponseType(typeof(InvitationInfo), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> SendEmail(long companyId, long invitationId)
    {
        try
        {
            var invitation = await _invitationService.SendEmailAsync(companyId, User.GetUserId(), invitationId);
            return StatusCode(StatusCodes.Status202Accepted, invitation);
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Consulta pública do convite: empresa, cargo, equipe (<c>teamName</c>, nulo se não houver), situação e expiração.</summary>
    /// <response code="404">Token inexistente.</response>
    [HttpGet("invitations/{token}")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(InvitationPublicInfo), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPublic(string token)
    {
        try
        {
            return Ok(await _invitationService.GetPublicAsync(token));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>
    /// Aceita o convite: o usuário vira membro ativo com o cargo do convite (ou é reativado) e entra na equipe do
    /// convite, se ela ainda existir.
    /// </summary>
    /// <response code="200">Membro criado/reativado. Se o aceite validou o email (mesmo email do convite), o corpo traz
    /// <c>auth</c> com token novo sem a restrição de email; senão <c>auth</c> é omitido.</response>
    /// <response code="403"><c>email_not_verified</c>: conta com email não validado e diferente do email do convite
    /// (com o mesmo email, o aceite valida o email).</response>
    /// <response code="409">Já é membro ativo da empresa.</response>
    /// <response code="422">Convite expirado ou revogado.</response>
    [HttpPost("invitations/{token}/accept")]
    [ProducesResponseType(typeof(InvitationAcceptResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Accept(string token)
    {
        try
        {
            return Ok(await _invitationService.AcceptAsync(token, User.GetUserId()));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }
}
