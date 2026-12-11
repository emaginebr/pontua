using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Pontua.DTO;

namespace Pontua.API.Filters;

/// <summary>
/// Rotas com dados de cartão ou CPF/CNPJ no corpo (008, R-09, FR-018/FR-019). Corpo ilegível ou com tipos inválidos →
/// <c>400</c> com a mensagem fixa <see cref="MESSAGE"/> e <b>sem</b> detalhes por campo: as mensagens do model binding
/// podem ecoar trechos do valor enviado. Roda antes do filtro automático do <c>[ApiController]</c>
/// (<c>ModelStateInvalidFilter</c>, ordem −2000), então a resposta padrão com <c>erros</c> nunca sai nessas rotas.
/// A validação de regras (FluentValidation) continua no serviço, com mensagens fixas que não repetem o valor.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class SensitivePayloadAttribute : Attribute, IActionFilter, IOrderedFilter
{
    public const string MESSAGE = "Dados inválidos. Confira os campos e tente de novo.";

    /// <summary>Antes do <c>ModelStateInvalidFilter</c> (−2000).</summary>
    public int Order => -3000;

    public void OnActionExecuting(ActionExecutingContext context)
    {
        if (context.ModelState.IsValid)
            return;

        context.Result = new BadRequestObjectResult(new ErrorResult { Sucesso = false, Mensagem = MESSAGE });
    }

    public void OnActionExecuted(ActionExecutedContext context)
    {
    }
}
