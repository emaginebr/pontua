using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pontua.API.Extensions;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.DTO;
using Pontua.DTO.Holidays;

namespace Pontua.API.Controllers;

/// <summary>Feriados da empresa (014): empresa inteira, por região ou por equipe. Só o responsável.</summary>
[ApiController]
[Route("api/companies/{companyId:long}/holidays")]
[Authorize]
[Produces("application/json")]
public class HolidaysController : ControllerBase
{
    private readonly IHolidayService _holidayService;

    public HolidaysController(IHolidayService holidayService)
    {
        _holidayService = holidayService;
    }

    /// <summary>Feriados do ano (padrão: ano corrente no fuso da empresa), ordenados por data.</summary>
    /// <response code="400">Ano inválido.</response>
    /// <response code="403">Não é o responsável.</response>
    [HttpGet]
    [ProducesResponseType(typeof(List<HolidayInfo>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> List(long companyId, [FromQuery] int? year = null)
    {
        try
        {
            return Ok(await _holidayService.ListAsync(companyId, User.GetUserId(), year));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Cadastra um feriado (empresa, região ou equipe).</summary>
    /// <response code="201">Feriado criado.</response>
    /// <response code="400">Campos inválidos, ou região/equipe que não é da empresa.</response>
    /// <response code="409">Já existe feriado na mesma data e abrangência.</response>
    [HttpPost]
    [ProducesResponseType(typeof(HolidayInfo), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(long companyId, [FromBody] HolidayInsertInfo info)
    {
        try
        {
            var holiday = await _holidayService.CreateAsync(companyId, User.GetUserId(), info);
            return StatusCode(StatusCodes.Status201Created, holiday);
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Renomeia o feriado (data e abrangência não mudam: remova e cadastre de novo).</summary>
    /// <response code="400">Nome inválido.</response>
    [HttpPut("{holidayId:long}")]
    [ProducesResponseType(typeof(HolidayInfo), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Rename(long companyId, long holidayId, [FromBody] HolidayUpdateInfo info)
    {
        try
        {
            return Ok(await _holidayService.RenameAsync(companyId, User.GetUserId(), holidayId, info));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Remove o feriado; os dias voltam a ser avaliados pela jornada.</summary>
    /// <response code="204">Feriado removido.</response>
    [HttpDelete("{holidayId:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(long companyId, long holidayId)
    {
        try
        {
            await _holidayService.DeleteAsync(companyId, User.GetUserId(), holidayId);
            return NoContent();
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>
    /// Inclui os feriados nacionais do ano que ainda faltam (idempotente: data que já tem feriado da empresa inteira é
    /// pulada; os removidos voltam).
    /// </summary>
    /// <response code="400">Ano inválido.</response>
    [HttpPost("national")]
    [ProducesResponseType(typeof(NationalHolidaysImportResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ImportNational(long companyId, [FromQuery] int? year = null)
    {
        try
        {
            return Ok(await _holidayService.ImportNationalAsync(companyId, User.GetUserId(), year));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }
}
