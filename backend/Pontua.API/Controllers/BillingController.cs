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
/// Dados de cobrança e cobranças da empresa (feature 005, US1). Só o responsável (FR-018); CPF/CNPJ sempre mascarado na
/// resposta (FR-024). Respostas neutras, sem ids, URLs ou nome do provedor; erros inesperados devolvem 500 com mensagem
/// fixa (008).
/// </summary>
[ApiController]
[Route("api/companies/{companyId:long}")]
[Authorize]
[Produces("application/json")]
public class BillingController : ControllerBase
{
    private readonly IBillingService _billingService;
    private readonly ISavedCardService _savedCardService;

    public BillingController(IBillingService billingService, ISavedCardService savedCardService)
    {
        _billingService = billingService;
        _savedCardService = savedCardService;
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
        catch (Exception ex) { return this.PaymentServerError(ex); }
    }

    /// <summary>
    /// Cria ou atualiza os dados de cobrança. <c>cpfCnpj</c> aceita com ou sem máscara (CPF ou CNPJ com dígitos
    /// verificadores válidos); obrigatório na criação e opcional na atualização (vazio mantém o atual). Se a empresa já tem
    /// cadastro de pagador, ele é atualizado junto.
    /// </summary>
    /// <remarks>
    /// Trocar o CPF/CNPJ muda o pagador: o cartão salvo da empresa é apagado e a resposta traz
    /// <c>savedCardRemoved: true</c> (008, R-10).
    /// </remarks>
    /// <response code="400">Campo inválido ou <c>payer_invalid</c> (documento recusado ao gerar cobranças).</response>
    /// <response code="403">Não é o responsável.</response>
    /// <response code="503"><c>payment_unavailable</c> ao atualizar o cadastro de pagador.</response>
    [HttpPut("billing-profile")]
    [SensitivePayload]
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
        catch (Exception ex) { return this.PaymentServerError(ex); }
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
        catch (Exception ex) { return this.PaymentServerError(ex); }
    }

    /// <summary>
    /// Cobrança com as instruções: PIX (copia e cola e QR) ou boleto (linha digitável e rota do PDF na própria API)
    /// enquanto aberta. Usada no polling (a cada 3 s): relê no serviço de pagamento se pendente e a última consulta
    /// passou de 30 s.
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
        catch (Exception ex) { return this.PaymentServerError(ex); }
    }

    /// <summary>
    /// PDF do boleto em aberto, lido no serviço de pagamento a cada pedido (sem URL externa).
    /// </summary>
    /// <response code="200">PDF (<c>application/pdf</c>, <c>Cache-Control: no-store</c>, anexo <c>boleto-{paymentId}.pdf</c>).</response>
    /// <response code="403">Não é o responsável.</response>
    /// <response code="404">Cobrança inexistente, de outra empresa ou que não é boleto em aberto.</response>
    /// <response code="503"><c>payment_unavailable</c>.</response>
    [HttpGet("payments/{paymentId:long}/boleto.pdf")]
    [Produces("application/pdf", "application/json")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetBoletoPdf(long companyId, long paymentId)
    {
        try
        {
            var pdf = await _billingService.GetBoletoPdfAsync(companyId, User.GetUserId(), paymentId);
            Response.Headers.CacheControl = "no-store";
            return File(pdf, "application/pdf", $"boleto-{paymentId}.pdf");
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return this.PaymentServerError(ex); }
    }

    /// <summary>
    /// Paga a renovação pendente ou vencida (corpo <c>PaymentInsertInfo</c>). Cartão: cobrado na hora — aprovado vale
    /// já (<c>200</c>, <c>result = applied</c>, desbloqueia), em análise <c>202</c>. PIX/boleto: <c>202</c> com as
    /// instruções da própria cobrança. Permitido com a empresa bloqueada.
    /// </summary>
    /// <response code="202">Aguardando pagamento (<c>result = pending</c>).</response>
    /// <response code="400">Dados do pagamento inválidos, <c>card_invalid</c> ou <c>saved_card_unavailable</c>.</response>
    /// <response code="402"><c>payment_refused</c>: cartão recusado (<c>dados</c>: a cobrança).</response>
    /// <response code="403">Não é o responsável.</response>
    /// <response code="404">Cobrança inexistente ou de outra empresa.</response>
    /// <response code="422"><c>payment_not_payable</c> ou <c>billing_profile_required</c>.</response>
    /// <response code="503"><c>payment_unavailable</c>.</response>
    [HttpPost("payments/{paymentId:long}/pay")]
    [SensitivePayload]
    [AllowWhenCompanyBlocked]
    [ProducesResponseType(typeof(PaymentCheckoutResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(PaymentCheckoutResult), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status402PaymentRequired)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Pay(long companyId, long paymentId, [FromBody] PaymentInsertInfo info)
    {
        try
        {
            var result = await _billingService.PayAsync(companyId, User.GetUserId(), paymentId, info);
            return result.Result == PlanCodes.RESULT_PENDING ? StatusCode(StatusCodes.Status202Accepted, result) : Ok(result);
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return this.PaymentServerError(ex); }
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
        catch (Exception ex) { return this.PaymentServerError(ex); }
    }

    /// <summary>Cartão salvo da empresa (bandeira, final e data em que foi salvo). Nunca o número nem o token.</summary>
    /// <response code="204">Não há cartão salvo.</response>
    /// <response code="403">Não é o responsável.</response>
    [HttpGet("saved-card")]
    [ProducesResponseType(typeof(SavedCardInfo), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetSavedCard(long companyId)
    {
        try
        {
            var card = await _savedCardService.GetAsync(companyId, User.GetUserId());
            return card == null ? NoContent() : Ok(card);
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return this.PaymentServerError(ex); }
    }

    /// <summary>
    /// Remove o cartão salvo da empresa (idempotente: responde igual sem cartão). Não altera a assinatura nem o meio das
    /// renovações. Permitido com a empresa bloqueada.
    /// </summary>
    /// <response code="403">Não é o responsável.</response>
    [HttpDelete("saved-card")]
    [AllowWhenCompanyBlocked]
    [ProducesResponseType(typeof(MessageResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> DeleteSavedCard(long companyId)
    {
        try
        {
            await _savedCardService.RemoveAsync(companyId, User.GetUserId());
            return Ok(new MessageResult { Mensagem = Pontua.Domain.Services.SavedCardService.REMOVED_MESSAGE });
        }
        catch (DomainException ex) { return this.DomainError(ex); }
        catch (Exception ex) { return this.PaymentServerError(ex); }
    }
}
