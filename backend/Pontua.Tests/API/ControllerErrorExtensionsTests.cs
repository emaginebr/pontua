using FluentAssertions;
using Pontua.API.Extensions;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Services;

namespace Pontua.Tests.API;

/// <summary>Envelope de erro: <c>codigo</c> das recusas com código (004).</summary>
public class ControllerErrorExtensionsTests
{
    [Theory]
    [InlineData(PositionService.ARCHIVED_MESSAGE)]
    [InlineData(MemberService.REACTIVATE_ARCHIVED_POSITION_MESSAGE)]
    public void ToErrorResult_ShouldCarryPositionArchivedCode_With422AndNoGap(string message)
    {
        var exception = new PositionArchivedException(message);

        var result = ControllerErrorExtensions.ToErrorResult(exception);

        ControllerErrorExtensions.StatusCodeFor(exception).Should().Be(422);
        result.Codigo.Should().Be("position_archived");
        result.Mensagem.Should().Be(message);
        result.Gap.Should().BeNull();
    }

    [Fact]
    public void ToErrorResult_ShouldKeepPlanLimitCode_AndOmitCodeForPlainBusinessRules()
    {
        ControllerErrorExtensions.ToErrorResult(new PlanLimitException(PlanLimitException.PLAN_LIMIT_POSITIONS, "x"))
            .Codigo.Should().Be("plan_limit_positions");
        ControllerErrorExtensions.ToErrorResult(new BusinessRuleException("x")).Codigo.Should().BeNull();
    }
}
