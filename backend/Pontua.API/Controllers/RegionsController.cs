using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pontua.API.Extensions;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.DTO;
using Pontua.DTO.Regions;

namespace Pontua.API.Controllers;

/// <summary>Regiões da empresa (014), usadas pelos feriados regionais. Só o responsável.</summary>
[ApiController]
[Route("api/companies/{companyId:long}/regions")]
[Authorize]
[Produces("application/json")]
public class RegionsController : ControllerBase
{
    private readonly IRegionService _regionService;

    public RegionsController(IRegionService regionService)
    {
        _regionService = regionService;
    }

    /// <summary>Regiões com o nº de equipes e de feriados que as usam.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(List<RegionInfo>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> List(long companyId)
    {
        try
        {
            return Ok(await _regionService.ListAsync(companyId, User.GetUserId()));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Cria uma região.</summary>
    /// <response code="201">Região criada.</response>
    /// <response code="409">Já existe região com o mesmo nome.</response>
    [HttpPost]
    [ProducesResponseType(typeof(RegionInfo), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(long companyId, [FromBody] RegionInsertInfo info)
    {
        try
        {
            var region = await _regionService.CreateAsync(companyId, User.GetUserId(), info);
            return StatusCode(StatusCodes.Status201Created, region);
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Renomeia a região.</summary>
    /// <response code="409">Já existe região com o mesmo nome.</response>
    [HttpPut("{regionId:long}")]
    [ProducesResponseType(typeof(RegionInfo), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Rename(long companyId, long regionId, [FromBody] RegionInsertInfo info)
    {
        try
        {
            return Ok(await _regionService.RenameAsync(companyId, User.GetUserId(), regionId, info));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Exclui a região se nenhuma equipe nem feriado a usa.</summary>
    /// <response code="204">Região excluída.</response>
    /// <response code="409">Região em uso (mensagem com as contagens).</response>
    [HttpDelete("{regionId:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(long companyId, long regionId)
    {
        try
        {
            await _regionService.DeleteAsync(companyId, User.GetUserId(), regionId);
            return NoContent();
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }
}
