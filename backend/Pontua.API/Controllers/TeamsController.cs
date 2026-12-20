using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pontua.API.Extensions;
using Pontua.API.Filters;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.DTO;
using Pontua.DTO.Teams;

namespace Pontua.API.Controllers;

/// <summary>
/// Equipes (feature 003): gestão pelo responsável (equipes e gerentes), colaboradores pelo responsável ou pelo gerente
/// da equipe, e a visão de equipes da tela principal. As rotas literais (<c>overview</c>, <c>unassigned</c>) são
/// declaradas antes das rotas com <c>{teamId:long}</c>.
/// </summary>
[ApiController]
[Route("api/companies/{companyId:long}/teams")]
[Authorize]
[Produces("application/json")]
public class TeamsController : ControllerBase
{
    private readonly ITeamService _teamService;
    private readonly ITeamOverviewService _overviewService;

    public TeamsController(ITeamService teamService, ITeamOverviewService overviewService)
    {
        _teamService = teamService;
        _overviewService = overviewService;
    }

    // ---------- Visão de equipes (rotas literais) ----------

    /// <summary>
    /// Resumo de hoje por equipe (FR-021): colaboradores ativos, sem marcação hoje (<c>missingToday</c>) e marcações
    /// pendentes de qualquer data. Responsável: todas as equipes e, por último, o grupo "Sem equipe" (<c>teamId</c>
    /// nulo) se houver membro ativo sem equipe; gerente: as equipes que gerencia. Equipes por nome.
    /// </summary>
    /// <response code="403">Membro comum (nem responsável nem gerente de equipe).</response>
    [HttpGet("overview")]
    [ProducesResponseType(typeof(List<TeamOverview>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetOverview(long companyId)
    {
        try
        {
            return Ok(await _overviewService.GetOverviewAsync(companyId, User.GetUserId()));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Situação de hoje dos membros ativos sem equipe, por nome (só o responsável).</summary>
    /// <response code="403">Não é o responsável.</response>
    [HttpGet("unassigned/collaborators")]
    [ProducesResponseType(typeof(List<CollaboratorStatus>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetUnassignedCollaborators(long companyId)
    {
        try
        {
            return Ok(await _overviewService.GetUnassignedAsync(companyId, User.GetUserId()));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    // ---------- Equipes ----------

    /// <summary>Equipes por nome (responsável: todas; gerente: as que gerencia).</summary>
    /// <response code="403">Membro comum (nem responsável nem gerente de equipe).</response>
    [HttpGet]
    [ProducesResponseType(typeof(List<TeamInfo>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> List(long companyId)
    {
        try
        {
            return Ok(await _teamService.ListAsync(companyId, User.GetUserId()));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Cria uma equipe (só o responsável).</summary>
    /// <response code="201">Equipe criada.</response>
    /// <response code="400">Nome vazio ou com mais de 80 caracteres.</response>
    /// <response code="403">Não é o responsável.</response>
    /// <response code="409">Nome já usado por outra equipe da empresa (sem diferenciar maiúsculas).</response>
    [HttpPost]
    [ProducesResponseType(typeof(TeamInfo), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(long companyId, [FromBody] TeamInsertInfo info)
    {
        try
        {
            var team = await _teamService.CreateAsync(companyId, User.GetUserId(), info);
            return CreatedAtAction(nameof(Get), new { companyId, teamId = team.TeamId }, team);
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Detalhe da equipe com gerentes e colaboradores (responsável ou gerente da equipe).</summary>
    /// <response code="403">Não é o responsável nem gerente desta equipe.</response>
    /// <response code="404">Equipe inexistente ou excluída.</response>
    [HttpGet("{teamId:long}")]
    [ProducesResponseType(typeof(TeamDetail), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(long companyId, long teamId)
    {
        try
        {
            return Ok(await _teamService.GetAsync(companyId, User.GetUserId(), teamId));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Renomeia a equipe e, com <c>regionId</c> no corpo, define ou tira a região (014). Só o responsável.</summary>
    /// <response code="400">Nome vazio ou com mais de 80 caracteres, ou região que não é da empresa.</response>
    /// <response code="403">Não é o responsável.</response>
    /// <response code="404">Equipe inexistente ou excluída.</response>
    /// <response code="409">Nome já usado por outra equipe da empresa.</response>
    [HttpPut("{teamId:long}")]
    [ProducesResponseType(typeof(TeamInfo), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Rename(long companyId, long teamId, [FromBody] TeamUpdateInfo info)
    {
        try
        {
            return Ok(await _teamService.RenameAsync(companyId, User.GetUserId(), teamId, info));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>
    /// Exclui a equipe (só o responsável): exclusão lógica, encerra os vínculos de colaboradores e gerentes e revoga
    /// os convites ativos da equipe (FR-009). O nome volta a ficar disponível.
    /// </summary>
    /// <response code="204">Equipe excluída.</response>
    /// <response code="403">Não é o responsável.</response>
    /// <response code="404">Equipe inexistente ou já excluída.</response>
    [HttpDelete("{teamId:long}")]
    [AllowWhenCompanyBlocked]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(long companyId, long teamId)
    {
        try
        {
            await _teamService.DeleteAsync(companyId, User.GetUserId(), teamId);
            return NoContent();
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    // ---------- Colaboradores (responsável ou gerente da equipe) ----------

    /// <summary>
    /// Inclui colaboradores (1 a 50 por vez); quem já é colaborador é ignorado. Devolve o detalhe atualizado.
    /// </summary>
    /// <response code="400"><c>memberIds</c> vazio ou com mais de 50 membros.</response>
    /// <response code="403">Não é o responsável nem gerente desta equipe.</response>
    /// <response code="404">Equipe ou membro inexistente.</response>
    /// <response code="409">Inclusão simultânea do mesmo membro.</response>
    /// <response code="422">Membro inativo.</response>
    [HttpPost("{teamId:long}/members")]
    [ProducesResponseType(typeof(TeamDetail), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> AddMembers(long companyId, long teamId, [FromBody] TeamMembersAddInfo info)
    {
        try
        {
            return Ok(await _teamService.AddMembersAsync(companyId, User.GetUserId(), teamId, info));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Remove o colaborador só desta equipe (sem efeito se ele já não era colaborador).</summary>
    /// <response code="204">Colaborador removido.</response>
    /// <response code="403">Não é o responsável nem gerente desta equipe.</response>
    /// <response code="404">Equipe ou membro inexistente.</response>
    [HttpDelete("{teamId:long}/members/{memberId:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RemoveMember(long companyId, long teamId, long memberId)
    {
        try
        {
            await _teamService.RemoveMemberAsync(companyId, User.GetUserId(), teamId, memberId);
            return NoContent();
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>
    /// Membros ativos da empresa que ainda não são colaboradores desta equipe, por nome, com as equipes atuais de cada
    /// um (máx. 50).
    /// </summary>
    /// <param name="companyId">Empresa.</param>
    /// <param name="teamId">Equipe.</param>
    /// <param name="search">Trecho do nome (opcional, sem diferenciar maiúsculas).</param>
    /// <response code="403">Não é o responsável nem gerente desta equipe.</response>
    /// <response code="404">Equipe inexistente ou excluída.</response>
    [HttpGet("{teamId:long}/candidates")]
    [ProducesResponseType(typeof(List<MemberPick>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ListCandidates(long companyId, long teamId, [FromQuery] string? search)
    {
        try
        {
            return Ok(await _teamService.ListCandidatesAsync(companyId, User.GetUserId(), teamId, search));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Situação de hoje dos colaboradores da equipe, por nome (responsável ou gerente da equipe).</summary>
    /// <response code="403">Não é o responsável nem gerente desta equipe.</response>
    /// <response code="404">Equipe inexistente ou excluída.</response>
    [HttpGet("{teamId:long}/collaborators")]
    [ProducesResponseType(typeof(List<CollaboratorStatus>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetCollaborators(long companyId, long teamId)
    {
        try
        {
            return Ok(await _overviewService.GetCollaboratorsAsync(companyId, User.GetUserId(), teamId));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    // ---------- Gerentes (só o responsável) ----------

    /// <summary>Designa um gerente (não precisa ser colaborador). Devolve o detalhe atualizado.</summary>
    /// <response code="400"><c>memberId</c> ausente.</response>
    /// <response code="403">Não é o responsável.</response>
    /// <response code="404">Equipe ou membro inexistente.</response>
    /// <response code="409">O membro já é gerente desta equipe.</response>
    /// <response code="422">Membro inativo.</response>
    [HttpPost("{teamId:long}/managers")]
    [ProducesResponseType(typeof(TeamDetail), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> AddManager(long companyId, long teamId, [FromBody] TeamManagerAddInfo info)
    {
        try
        {
            return Ok(await _teamService.AddManagerAsync(companyId, User.GetUserId(), teamId, info));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Remove a gerência do membro nesta equipe (sem efeito se ele já não era gerente).</summary>
    /// <response code="204">Gerência removida.</response>
    /// <response code="403">Não é o responsável.</response>
    /// <response code="404">Equipe ou membro inexistente.</response>
    [HttpDelete("{teamId:long}/managers/{memberId:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RemoveManager(long companyId, long teamId, long memberId)
    {
        try
        {
            await _teamService.RemoveManagerAsync(companyId, User.GetUserId(), teamId, memberId);
            return NoContent();
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }
}
