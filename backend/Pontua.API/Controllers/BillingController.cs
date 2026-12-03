using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pontua.API.Extensions;
using Pontua.API.Filters;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.DTO;
using Pontua.DTO.Billing;

namespace Pontua.API.Controllers;

/// <summary>
/// Dados de cobrança e cobranças da empresa (feature 005, US1). Só o responsável (FR-018); CPF/CNPJ sempre mascarado na
/// resposta (FR-024).
/// </summary>
[ApiController]
[Route("api/companies/{companyId:long}")]
[Authorize]
[Produces("application/json")]
public class BillingController : ControllerBase
{
    private readonly IBillingService _billingService;

    public BillingController(IBillingService billingService)
    {
        _billingService = billingService;
    }

    /// <summary>Dados de cobrança (nome, CPF/CNPJ mascarado, tipo de pessoa, e-mail).</summary>
    /// <response code="403">Não é o responsável.</response>
    /// <response code="404">Empresa sem vínculo ou dados de cobrança ainda não informados.</response>
    [HttpGet("billing-profile")]
    [ProducesResponseType(typeof(BillingProfileInfo), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetProfile(long companyId)
    {
        try
        {
            return Ok(await _billingService.GetProfileAsync(companyId, User.GetUserId()));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>
    /// Cria ou atualiza os dados de cobrança. <c>cpfCnpj</c> aceita com ou sem máscara (CPF ou CNPJ com dígitos
    /// verificadores válidos); obrigatório na criação e opcional na atualização (vazio mantém o atual). Se a empresa já é
    /// cliente no Asaas, o cadastro lá é atualizado junto.
    /// </summary>
    /// <response code="400">Campo inválido (inclui recusa do Asaas no campo <c>cpfCnpj</c>/<c>email</c>).</response>
    /// <response code="403">Não é o responsável.</response>
    /// <response code="503"><c>payment_gateway_unavailable</c> ao atualizar o cliente no Asaas.</response>
    [HttpPut("billing-profile")]
    [AllowWhenCompanyBlocked]
    [ProducesResponseType(typeof(BillingProfileInfo), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> SaveProfile(long companyId, [FromBody] BillingProfileInsertInfo info)
    {
        try
        {
            return Ok(await _billingService.SaveProfileAsync(companyId, User.GetUserId(), info));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Cobranças da empresa (contratações, trocas e renovações), mais recentes primeiro, no máximo 50.</summary>
    /// <response code="403">Não é o responsável.</response>
    [HttpGet("payments")]
    [ProducesResponseType(typeof(List<PaymentInfo>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ListPayments(long companyId)
    {
        try
        {
            return Ok(await _billingService.ListPaymentsAsync(companyId, User.GetUserId()));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>
    /// Cobrança com as instruções: PIX (payload copiável e QR) ou boleto (linha digitável e PDF) enquanto aberta; cartão
    /// usa <c>invoiceUrl</c>. Reconcilia com o Asaas se a última consulta passou de 30 s.
    /// </summary>
    /// <response code="403">Não é o responsável.</response>
    /// <response code="404">Cobrança inexistente ou de outra empresa.</response>
    [HttpGet("payments/{paymentId:long}")]
    [ProducesResponseType(typeof(PaymentDetailInfo), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetPayment(long companyId, long paymentId)
    {
        try
        {
            return Ok(await _billingService.GetPaymentAsync(companyId, User.GetUserId(), paymentId));
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }

    /// <summary>Cancela a tentativa de troca de plano aguardando pagamento (idempotente).</summary>
    /// <response code="204">Cancelada (ou já estava cancelada).</response>
    /// <response code="403">Não é o responsável.</response>
    /// <response code="404">Cobrança inexistente ou de outra empresa.</response>
    /// <response code="422">Renovação, ou cobrança já paga.</response>
    [HttpPost("payments/{paymentId:long}/cancel")]
    [AllowWhenCompanyBlocked]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> CancelPayment(long companyId, long paymentId)
    {
        try
        {
            await _billingService.CancelPaymentAsync(companyId, User.GetUserId(), paymentId);
            return NoContent();
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return StatusCode(500, ex.Message); }
    }
}
