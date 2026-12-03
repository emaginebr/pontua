using FluentAssertions;
using Pontua.Domain.Enums;
using Pontua.Domain.Models;
using Pontua.Domain.Services;

namespace Pontua.Tests.Domain;

public class PlanCatalogTests
{
    [Fact]
    public void All_ShouldHaveTheFourPlansInOrder()
    {
        PlanCatalog.All.Select(p => (p.Code, p.Name, p.Order)).Should().Equal(
            (PlanCode.Free, "Grátis", 0),
            (PlanCode.Team, "Equipe", 1),
            (PlanCode.Business, "Empresa", 2),
            (PlanCode.Unlimited, "Ilimitado", 3));
    }

    [Fact]
    public void All_ShouldHaveLimitsAndPricesOfTheDataModel()
    {
        PlanCatalog.All.Select(p => (p.MaxTeams, p.MaxMembers, p.MonthlyCents, p.YearlyCents)).Should().Equal(
            ((int?)0, (int?)10, 0, 0),
            ((int?)5, (int?)30, 3990, 39900),
            ((int?)15, (int?)100, 9990, 95900),
            ((int?)null, (int?)null, 24990, 224900));
    }

    [Fact]
    public void YearlyDiscountPercent_ShouldBe0_16_7_20_And25()
    {
        PlanCatalog.All.Select(p => p.YearlyDiscountPercent).Should().Equal(0, 16.7, 20, 25);
    }

    [Fact]
    public void PricePerCollaborator_ShouldDecreaseFromTeamToBusiness()
    {
        static double PerMember(PlanDefinition plan, BillingPeriod period) =>
            (double)plan.PriceCents(period) / plan.MaxMembers!.Value;

        PerMember(PlanCatalog.Team, BillingPeriod.Monthly).Should().BeGreaterThan(PerMember(PlanCatalog.Business, BillingPeriod.Monthly));
        PerMember(PlanCatalog.Team, BillingPeriod.Yearly).Should().BeGreaterThan(PerMember(PlanCatalog.Business, BillingPeriod.Yearly));
    }

    [Theory]
    [InlineData(PlanCode.Team, BillingPeriod.Monthly, 3990)]
    [InlineData(PlanCode.Team, BillingPeriod.Yearly, 39900)]
    [InlineData(PlanCode.Unlimited, BillingPeriod.Yearly, 224900)]
    [InlineData(PlanCode.Free, BillingPeriod.Monthly, 0)]
    public void PriceCents_ShouldReturnThePriceOfThePeriod(PlanCode code, BillingPeriod period, int expected)
    {
        PlanCatalog.PriceCents(code, period).Should().Be(expected);
    }

    [Theory]
    [InlineData("free", PlanCode.Free)]
    [InlineData("Team", PlanCode.Team)]
    [InlineData(" business ", PlanCode.Business)]
    [InlineData("unlimited", PlanCode.Unlimited)]
    public void ParsePlan_ShouldAcceptTheJsonCodes(string value, PlanCode expected)
    {
        PlanCatalog.ParsePlan(value).Should().Be(expected);
        PlanCatalog.CodeOf(expected).Should().Be(value.Trim().ToLowerInvariant());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("gold")]
    [InlineData("0")]
    public void ParsePlan_ShouldReturnNull_WhenUnknown(string? value)
    {
        PlanCatalog.ParsePlan(value).Should().BeNull();
    }

    [Fact]
    public void EffectiveLimits_ShouldBeTheMinimumWithTheScheduledPlan()
    {
        var subscription = new CompanySubscription();
        subscription.StartPeriod(PlanCode.Business, BillingPeriod.Yearly, DateTime.UtcNow);
        subscription.ScheduledPlan = PlanCode.Team;

        var limits = PlanCatalog.EffectiveLimits(subscription);

        limits.MaxTeams.Should().Be(5);
        limits.MaxMembers.Should().Be(30);
        limits.TeamsLimitedBySchedule.Should().BeTrue();
        limits.MembersLimitedBySchedule.Should().BeTrue();
    }

    [Fact]
    public void Gap_ShouldCountReservedSeatsInMembersToDeactivate()
    {
        var gap = PlanCatalog.Gap(PlanCatalog.Team, new PlanUsage(Members: 40, ReservedSeats: 3, Teams: 7, Positions: 4));

        gap.TeamsToRemove.Should().Be(2);
        gap.MembersToDeactivate.Should().Be(13);
        gap.SeatsInInvitations.Should().Be(3);
        gap.Fits.Should().BeFalse();
        PlanCatalog.Gap(PlanCatalog.Unlimited, new PlanUsage(1000, 50, 300, 900)).Fits.Should().BeTrue();
    }

    // ---------------------------------------------------------------- Cargos (adendo, R-13)

    [Fact]
    public void MaxPositions_ShouldBe3_10_25_AndUnlimited()
    {
        PlanCatalog.All.Select(p => p.MaxPositions).Should().Equal(3, 10, 25, null);
        PlanCatalog.All.Select(PlanCatalog.ToItem).Select(i => i.MaxPositions).Should().Equal(3, 10, 25, null);
    }

    [Fact]
    public void EffectiveLimits_ShouldTakeTheMinimumOfPositions_AndFlagTheSchedule()
    {
        var subscription = new CompanySubscription();
        subscription.StartPeriod(PlanCode.Unlimited, BillingPeriod.Yearly, DateTime.UtcNow);
        PlanCatalog.EffectiveLimits(subscription).MaxPositions.Should().BeNull();

        subscription.ScheduledPlan = PlanCode.Business;
        var limits = PlanCatalog.EffectiveLimits(subscription);

        limits.MaxPositions.Should().Be(25);
        limits.PositionsLimitedBySchedule.Should().BeTrue();
    }

    [Fact]
    public void Gap_ShouldCountPositionsToRemove()
    {
        var gap = PlanCatalog.Gap(PlanCatalog.Free, new PlanUsage(Members: 8, ReservedSeats: 0, Teams: 0, Positions: 6));

        gap.PositionsToRemove.Should().Be(3);
        gap.TeamsToRemove.Should().Be(0);
        gap.MembersToDeactivate.Should().Be(0);
        gap.Fits.Should().BeFalse();
        PlanCatalog.Gap(PlanCatalog.Free, new PlanUsage(8, 0, 0, 3)).Fits.Should().BeTrue();
    }

    [Fact]
    public void IsOverLimit_ShouldConsiderPositions()
    {
        PlanCatalog.IsOverLimit(PlanCatalog.Free, new PlanUsage(1, 0, 0, 4)).Should().BeTrue();
        PlanCatalog.IsOverLimit(PlanCatalog.Free, new PlanUsage(1, 0, 0, 3)).Should().BeFalse();
        PlanCatalog.IsOverLimit(PlanCatalog.Unlimited, new PlanUsage(1, 0, 0, 999)).Should().BeFalse();
    }
}
