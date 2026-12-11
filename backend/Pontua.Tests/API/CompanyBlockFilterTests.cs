using System.Reflection;
using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using Moq;
using Pontua.API.Controllers;
using Pontua.API.Filters;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.DTO;

namespace Pontua.Tests.API;

/// <summary>
/// Filtro global de bloqueio (005, US3 / T034; R-06). A lista de ações permitidas com a empresa bloqueada é exatamente a
/// de contracts/api.md › "Ações permitidas com a empresa bloqueada" — conferida por reflexão sobre todos os controllers.
/// </summary>
public class CompanyBlockFilterTests
{
    private const long COMPANY = 3;
    private const long OTHER_COMPANY = 4;
    private const long USER = 7;

    /// <summary>contracts/api.md › Ações permitidas (todo GET também é permitido).</summary>
    private static readonly string[] EXPECTED_ALLOWED =
    {
        "POST api/companies/{companyId:long}/members/{memberId:long}/deactivate",
        "DELETE api/companies/{companyId:long}/teams/{teamId:long}",
        "DELETE api/companies/{companyId:long}/positions/{positionId:long}",
        "POST api/companies/{companyId:long}/positions/{positionId:long}/archive",
        "POST api/companies/{companyId:long}/invitations/{invitationId:long}/revoke",
        "POST api/companies/{companyId:long}/plan/change",
        "POST api/companies/{companyId:long}/plan/scheduled-change/cancel",
        "PUT api/companies/{companyId:long}/plan/payment-method",
        "PUT api/companies/{companyId:long}/billing-profile",
        "POST api/companies/{companyId:long}/payments/{paymentId:long}/cancel",
        "POST api/companies/{companyId:long}/payments/{paymentId:long}/pay", // 008: pagar a renovação desbloqueia
        "DELETE api/companies/{companyId:long}/saved-card", // 008 (R-10): remover o cartão salvo no bloqueio
        "POST api/companies/{companyId:long}/punches/offline"
    };

    private readonly Mock<ISubscriptionService> _subscriptions = new();
    private readonly Mock<ICompanyAccessPolicy> _access = new();

    public CompanyBlockFilterTests()
    {
        _subscriptions.Setup(s => s.GetBlockedAtAsync(COMPANY)).ReturnsAsync(new DateTime(2027, 1, 4, 3, 0, 0, DateTimeKind.Utc));
        _subscriptions.Setup(s => s.GetBlockedAtAsync(OTHER_COMPANY)).ReturnsAsync((DateTime?)null);
        SetRole(isOwner: false);
    }

    private void SetRole(bool isOwner, bool isActive = true) =>
        _access.Setup(a => a.GetContextAsync(COMPANY, USER)).ReturnsAsync(new AccessContext
        {
            CompanyId = COMPANY, UserId = USER, MemberId = isActive ? 12 : null, IsActive = isActive, IsOwner = isOwner
        });

    // ---------- Reflexão sobre todos os controllers ----------

    private sealed record ActionRoute(string Verb, string Template, MethodInfo Method);

    private static IEnumerable<ActionRoute> AllActions() =>
        typeof(PlanController).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(controller =>
            {
                var prefix = controller.GetCustomAttribute<RouteAttribute>()?.Template ?? string.Empty;
                return controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                    .SelectMany(method => method.GetCustomAttributes<HttpMethodAttribute>().SelectMany(http =>
                        http.HttpMethods.Select(verb => new ActionRoute(verb,
                            string.IsNullOrEmpty(http.Template) ? prefix : $"{prefix}/{http.Template}", method))));
            });

    private static bool IsMutating(string verb) => verb is "POST" or "PUT" or "PATCH" or "DELETE";

    [Fact]
    public void AllowedList_ShouldBeExactlyTheOneInTheContract()
    {
        var allowed = AllActions()
            .Where(a => a.Method.GetCustomAttribute<AllowWhenCompanyBlockedAttribute>() != null)
            .Select(a => $"{a.Verb} {a.Template}")
            .ToList();

        allowed.Should().BeEquivalentTo(EXPECTED_ALLOWED);
    }

    [Fact]
    public async Task EveryOtherMutatingCompanyAction_ShouldBeRefused()
    {
        var blocked = AllActions()
            .Where(a => IsMutating(a.Verb) && a.Template.Contains("{companyId")
                        && !EXPECTED_ALLOWED.Contains($"{a.Verb} {a.Template}"))
            .ToList();
        blocked.Should().NotBeEmpty();
        blocked.Select(a => a.Template).Should().Contain(new[]
        {
            "api/companies/{companyId:long}/punches", "api/companies/{companyId:long}/teams",
            "api/companies/{companyId:long}/positions", "api/companies/{companyId:long}/invitations",
            "api/companies/{companyId:long}/members/{memberId:long}/reactivate"
        });

        foreach (var action in blocked)
        {
            var (result, nextCalled) = await RunAsync(action.Method, action.Verb, COMPANY);
            nextCalled.Should().BeFalse($"{action.Verb} {action.Template} deve ser recusada");
            result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(422);
        }
    }

    [Fact]
    public async Task AllowedActions_ShouldPass()
    {
        foreach (var action in AllActions().Where(a => EXPECTED_ALLOWED.Contains($"{a.Verb} {a.Template}")))
            (await RunAsync(action.Method, action.Verb, COMPANY)).NextCalled.Should().BeTrue(action.Template);
        _subscriptions.Verify(s => s.GetBlockedAtAsync(It.IsAny<long>()), Times.Never, "permitida nem consulta o bloqueio");
    }

    // ---------- Comportamento ----------

    private static MethodInfo Action<T>(string name) => typeof(T).GetMethod(name)!;

    [Fact]
    public async Task Refusal_ShouldUseTheEnvelopeWithCode_AndTheMemberMessage()
    {
        var (result, nextCalled) = await RunAsync(Action<TeamsController>("Create"), "POST", COMPANY);

        nextCalled.Should().BeFalse();
        var body = result.Should().BeOfType<ObjectResult>().Which.Value.Should().BeOfType<ErrorResult>().Subject;
        body.Codigo.Should().Be("company_blocked");
        body.Mensagem.Should().Be(CompanyBlockedException.MEMBER_MESSAGE);
    }

    [Fact]
    public async Task Refusal_ShouldUseTheOwnerMessage_ForTheOwner()
    {
        SetRole(isOwner: true);

        var (result, _) = await RunAsync(Action<PunchesController>("Punch"), "POST", COMPANY);

        ((ErrorResult)((ObjectResult)result!).Value!).Mensagem.Should().Be(CompanyBlockedException.OWNER_MESSAGE);
    }

    [Fact]
    public async Task Get_ShouldAlwaysPass_WithoutQueryingTheBlock()
    {
        (await RunAsync(Action<TeamsController>("List"), "GET", COMPANY)).NextCalled.Should().BeTrue();
        _subscriptions.Verify(s => s.GetBlockedAtAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task AnotherCompanyOfTheSameUser_ShouldPass()
    {
        (await RunAsync(Action<TeamsController>("Create"), "POST", OTHER_COMPANY)).NextCalled.Should().BeTrue();
    }

    [Fact]
    public async Task NonMember_ShouldPassToTheAction_WhichAnswers404()
    {
        SetRole(isOwner: false, isActive: false);

        (await RunAsync(Action<TeamsController>("Create"), "POST", COMPANY)).NextCalled.Should().BeTrue();
    }

    [Fact]
    public async Task RoutesWithoutCompanyId_ShouldPass()
    {
        (await RunAsync(Action<InvitationsController>("Accept"), "POST", null)).NextCalled.Should().BeTrue();
        _subscriptions.Verify(s => s.GetBlockedAtAsync(It.IsAny<long>()), Times.Never);
    }

    private async Task<(IActionResult? Result, bool NextCalled)> RunAsync(MethodInfo method, string verb, long? companyId)
    {
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("sub", USER.ToString()) }, "test"))
        };
        httpContext.Request.Method = verb;
        var routeData = new RouteData();
        if (companyId != null)
            routeData.Values[CompanyBlockFilter.COMPANY_ID_ROUTE_KEY] = companyId.Value.ToString();
        var descriptor = new ControllerActionDescriptor { MethodInfo = method, ControllerTypeInfo = method.DeclaringType!.GetTypeInfo() };
        var context = new ActionExecutingContext(
            new ActionContext(httpContext, routeData, descriptor), new List<IFilterMetadata>(), new Dictionary<string, object?>(), new object());

        var nextCalled = false;
        var filter = new CompanyBlockFilter(_subscriptions.Object, _access.Object);
        await filter.OnActionExecutionAsync(context, () =>
        {
            nextCalled = true;
            return Task.FromResult(new ActionExecutedContext(context, new List<IFilterMetadata>(), new object()));
        });
        return (context.Result, nextCalled);
    }
}
