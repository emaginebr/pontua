using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Pontua.API.Filters;
using Pontua.DTO;

namespace Pontua.Tests.API;

/// <summary>Rotas com cartão/CPF (008 T011): corpo inválido → 400 com mensagem fixa, sem detalhes por campo.</summary>
public class SensitivePayloadAttributeTests
{
    private static ActionExecutingContext Context(Action<Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary>? setup = null)
    {
        var actionContext = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());
        setup?.Invoke(actionContext.ModelState);
        return new ActionExecutingContext(actionContext, new List<IFilterMetadata>(), new Dictionary<string, object?>(), new object());
    }

    [Fact]
    public void InvalidModelState_ShouldReturnFixedMessage_WithoutEchoingTheValue()
    {
        var context = Context(m => m.AddModelError("payment.creditCard.number",
            "The JSON value '5162306219378829' could not be converted."));

        new SensitivePayloadAttribute().OnActionExecuting(context);

        var result = context.Result.Should().BeOfType<BadRequestObjectResult>().Which;
        var body = result.Value.Should().BeOfType<ErrorResult>().Which;
        body.Mensagem.Should().Be("Dados inválidos. Confira os campos e tente de novo.");
        body.Erros.Should().BeNullOrEmpty();
        System.Text.Json.JsonSerializer.Serialize(body).Should().NotContain("5162306219378829");
    }

    [Fact]
    public void ValidModelState_ShouldLetTheActionRun()
    {
        var context = Context();

        new SensitivePayloadAttribute().OnActionExecuting(context);

        context.Result.Should().BeNull();
    }

    [Fact]
    public void Filter_ShouldRunBeforeTheApiControllerModelStateFilter() =>
        new SensitivePayloadAttribute().Order.Should().BeLessThan(-2000);
}
