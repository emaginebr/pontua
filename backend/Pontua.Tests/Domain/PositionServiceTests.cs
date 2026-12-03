using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Pontua.Application.Json;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.Domain.Validators;
using Pontua.DTO.Positions;
using Pontua.DTO.Schedules;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Tests.Domain;

/// <summary>Testes de <see cref="ScheduleInputValidator"/>, <see cref="ScheduleFactory"/> e <see cref="PositionService"/>.</summary>
public class PositionServiceTests
{
    private static readonly DateTime NOW = new(2026, 11, 25, 15, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly TODAY = new(2026, 11, 25);

    private const long COMPANY = 3;
    private const long OWNER_USER = 7;
    private const long EMPLOYEE_USER = 9;
    private const long ATENDENTE = 40;
    private const long CAIXA = 41;

    private readonly Mock<IPositionRepository<Position>> _positions = new();
    private readonly Mock<IScheduleRepository<Schedule>> _schedules = new();
    private readonly Mock<IMemberRepository<Member, MemberPosition>> _members = new();
    private readonly Mock<ICompanyRepository<Company>> _companies = new();
    private readonly Mock<IInvitationRepository<Invitation>> _invitations = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<ICompanyAccessPolicy> _access = new();
    private readonly Mock<IPlanLimitGuard> _planLimitGuard = new();
    private readonly Mock<IClock> _clock = new();
    private readonly ScheduleInputValidator _scheduleValidator = new();
    private readonly PositionService _sut;

    public PositionServiceTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(NOW);
        _companies.Setup(r => r.GetByIdAsync(COMPANY))
            .ReturnsAsync(new Company { CompanyId = COMPANY, Name = "Padaria Sol", OwnerUserId = OWNER_USER });

        var ownerContext = new AccessContext
        {
            CompanyId = COMPANY, UserId = OWNER_USER, MemberId = 12, IsActive = true, IsOwner = true
        };
        var employeeContext = new AccessContext
        {
            CompanyId = COMPANY, UserId = EMPLOYEE_USER, MemberId = 14, IsActive = true
        };
        _access.Setup(a => a.RequireMemberAsync(COMPANY, OWNER_USER)).ReturnsAsync(ownerContext);
        _access.Setup(a => a.RequireOwnerAsync(COMPANY, OWNER_USER)).ReturnsAsync(ownerContext);
        _access.Setup(a => a.RequireMemberAsync(COMPANY, EMPLOYEE_USER)).ReturnsAsync(employeeContext);
        _access.Setup(a => a.RequireOwnerAsync(COMPANY, EMPLOYEE_USER))
            .ThrowsAsync(new ForbiddenException("Somente o responsável pela empresa pode realizar esta operação."));

        _positions.Setup(r => r.GetByIdAsync(COMPANY, ATENDENTE))
            .ReturnsAsync(new Position { PositionId = ATENDENTE, CompanyId = COMPANY, Name = "Atendente" });
        _positions.Setup(r => r.GetByIdAsync(COMPANY, CAIXA))
            .ReturnsAsync(new Position { PositionId = CAIXA, CompanyId = COMPANY, Name = "Caixa" });
        _positions.Setup(r => r.InsertAsync(It.IsAny<Position>())).ReturnsAsync((Position p) =>
        {
            p.PositionId = 50;
            return p;
        });
        _positions.Setup(r => r.UpdateAsync(It.IsAny<Position>())).ReturnsAsync((Position p) => p);
        _schedules.Setup(r => r.InsertAsync(It.IsAny<Schedule>())).ReturnsAsync((Schedule s) =>
        {
            s.ScheduleId = 90;
            return s;
        });
        _schedules.Setup(r => r.ListByPositionsAsync(It.IsAny<IEnumerable<long>>())).ReturnsAsync(new List<Schedule>());
        _positions.Setup(r => r.ListWithMemberHistoryAsync(It.IsAny<IEnumerable<long>>())).ReturnsAsync(new HashSet<long>());

        SetupMembers();

        _sut = new PositionService(
            _positions.Object,
            _schedules.Object,
            _members.Object,
            _companies.Object,
            _invitations.Object,
            _unitOfWork.Object,
            _access.Object,
            _planLimitGuard.Object,
            new CompanyClock(_clock.Object),
            _clock.Object,
            new PositionInsertInfoValidator(),
            new PositionUpdateInfoValidator(),
            _scheduleValidator,
            NullLogger<PositionService>.Instance);
    }

    /// <summary>
    /// Membros: 12 (ativo, Atendente), 14 (ativo, Caixa → Atendente a partir de amanhã), 15 (inativo, Atendente).
    /// Hoje: Atendente tem 1 ativo; Caixa tem 1 ativo.
    /// </summary>
    private void SetupMembers(params Member[] extra)
    {
        var members = new List<Member>
        {
            new() { MemberId = 12, CompanyId = COMPANY, UserId = OWNER_USER, Status = MemberStatus.Active },
            new() { MemberId = 14, CompanyId = COMPANY, UserId = EMPLOYEE_USER, Status = MemberStatus.Active },
            new() { MemberId = 15, CompanyId = COMPANY, UserId = 10, Status = MemberStatus.Inactive }
        };
        members.AddRange(extra);
        var history = new List<MemberPosition>
        {
            new() { MemberId = 12, PositionId = ATENDENTE, EffectiveFrom = TODAY.AddDays(-30) },
            new() { MemberId = 14, PositionId = CAIXA, EffectiveFrom = TODAY.AddDays(-30) },
            new() { MemberId = 14, PositionId = ATENDENTE, EffectiveFrom = TODAY.AddDays(1) },
            new() { MemberId = 15, PositionId = ATENDENTE, EffectiveFrom = TODAY.AddDays(-30) }
        };
        _members.Setup(r => r.ListByCompanyAsync(COMPANY)).ReturnsAsync(members);
        _members.Setup(r => r.ListPositionHistoryAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((IEnumerable<long> ids) => history.Where(mp => ids.Contains(mp.MemberId)).ToList());
    }

    private static ScheduleInput Weekly(DateOnly? effectiveFrom = null) => new()
    {
        Mode = "weekly",
        EffectiveFrom = effectiveFrom,
        WeeklyMinutes = 2640,
        WorkDays = new List<int> { 1, 2, 3, 4, 5 },
        DailyMinutes = 528,
        Periods = new List<SchedulePeriodInput>
        {
            new() { Name = "Entrada", ExpectedTime = new TimeOnly(8, 0) },
            new() { Name = "Pausa", ExpectedTime = new TimeOnly(12, 0) },
            new() { Name = "Retorno", ExpectedTime = new TimeOnly(13, 0) },
            new() { Name = "Saída", ExpectedTime = new TimeOnly(17, 48) }
        }
    };

    /// <summary>Diário: seg–sex Entrada/Saída flexíveis (480 min) e sábado Entrada 08:00 / Saída 12:00 (240 min).</summary>
    private static ScheduleInput Daily()
    {
        var days = Enumerable.Range(1, 5).Select(day => new ScheduleDayInput
        {
            DayOfWeek = day,
            DailyMinutes = 480,
            Periods = new List<SchedulePeriodInput> { new() { Name = "Entrada" }, new() { Name = "Saída" } }
        }).ToList();
        days.Add(new ScheduleDayInput
        {
            DayOfWeek = 6,
            DailyMinutes = 240,
            Periods = new List<SchedulePeriodInput>
            {
                new() { Name = "Entrada", ExpectedTime = new TimeOnly(8, 0) },
                new() { Name = "Saída", ExpectedTime = new TimeOnly(12, 0) }
            }
        });
        return new ScheduleInput { Mode = "daily", WeeklyMinutes = 2640, Days = days };
    }

    private static Schedule Version(long scheduleId, long positionId, DateOnly effectiveFrom, int dailyMinutes = 480)
    {
        var input = Weekly();
        input.DailyMinutes = dailyMinutes;
        var schedule = ScheduleFactory.Create(input, COMPANY, positionId, null, effectiveFrom, OWNER_USER, NOW);
        schedule.ScheduleId = scheduleId;
        return schedule;
    }

    // ---------------------------------------------------------------- ScheduleInputValidator

    [Fact]
    public async Task ScheduleInputValidator_ShouldAccept_WhenWeeklyScheduleIsComplete()
    {
        var result = await _scheduleValidator.ValidateAsync(Weekly());

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task ScheduleInputValidator_ShouldAccept_WhenDailyScheduleHasFlexiblePeriodsWithoutTime()
    {
        var result = await _scheduleValidator.ValidateAsync(Daily());

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task ScheduleInputValidator_ShouldReject_WhenWeeklyModeHasNoWorkDaysDailyMinutesOrPeriods()
    {
        var input = new ScheduleInput { Mode = "weekly", WeeklyMinutes = 2400 };

        var result = await _scheduleValidator.ValidateAsync(input);

        result.Errors.Select(e => e.PropertyName).Should().Contain(new[] { "WorkDays", "DailyMinutes", "Periods" });
    }

    [Fact]
    public async Task ScheduleInputValidator_ShouldReject_WhenDailyModeRepeatsDayOfWeek()
    {
        var input = Daily();
        input.Days![1].DayOfWeek = input.Days[0].DayOfWeek;

        var result = await _scheduleValidator.ValidateAsync(input);

        result.Errors.Should().Contain(e => e.PropertyName == "Days");
    }

    [Fact]
    public async Task ScheduleInputValidator_ShouldReject_WhenExpectedTimesAreNotIncreasing()
    {
        var input = Weekly();
        input.Periods![2].ExpectedTime = new TimeOnly(11, 0);

        var result = await _scheduleValidator.ValidateAsync(input);

        result.Errors.Should().Contain(e => e.ErrorMessage.Contains("crescentes"));
    }

    [Fact]
    public async Task ScheduleInputValidator_ShouldReject_WhenDayHasMoreThan12Periods()
    {
        var input = Weekly();
        input.Periods = Enumerable.Range(1, 13).Select(i => new SchedulePeriodInput { Name = $"P{i}" }).ToList();

        var result = await _scheduleValidator.ValidateAsync(input);

        result.Errors.Should().Contain(e => e.PropertyName == "Periods");
    }

    [Theory]
    [InlineData("monthly", 2400, 480, 1)]
    [InlineData("weekly", 0, 480, 1)]
    [InlineData("weekly", 10081, 480, 1)]
    [InlineData("weekly", 2400, 0, 1)]
    [InlineData("weekly", 2400, 1441, 1)]
    [InlineData("weekly", 2400, 480, 7)]
    public async Task ScheduleInputValidator_ShouldReject_WhenValuesAreOutOfRange(string mode, int weekly, int daily, int workDay)
    {
        var input = Weekly();
        input.Mode = mode;
        input.WeeklyMinutes = weekly;
        input.DailyMinutes = daily;
        input.WorkDays = new List<int> { workDay };

        var result = await _scheduleValidator.ValidateAsync(input);

        result.IsValid.Should().BeFalse();
    }

    // ---------------------------------------------------------------- ScheduleFactory

    [Fact]
    public void Create_ShouldStoreSharedPeriodsWithNullDayOfWeek_WhenModeIsWeekly()
    {
        var schedule = ScheduleFactory.Create(Weekly(), COMPANY, ATENDENTE, null, TODAY, OWNER_USER, NOW);

        schedule.Mode.Should().Be(ScheduleMode.Weekly);
        schedule.PositionId.Should().Be(ATENDENTE);
        schedule.MemberId.Should().BeNull();
        schedule.Days.Should().HaveCount(5).And.OnlyContain(d => d.DailyMinutes == 528);
        schedule.Periods.Should().HaveCount(4).And.OnlyContain(p => p.DayOfWeek == null);
        schedule.Periods.Select(p => p.Sequence).Should().Equal(1, 2, 3, 4);
    }

    [Fact]
    public void Create_ShouldStorePeriodsPerDay_WhenModeIsDaily()
    {
        var schedule = ScheduleFactory.Create(Daily(), COMPANY, ATENDENTE, null, TODAY, OWNER_USER, NOW);

        schedule.Mode.Should().Be(ScheduleMode.Daily);
        schedule.Days.Should().HaveCount(6);
        schedule.Periods.Should().HaveCount(12).And.OnlyContain(p => p.DayOfWeek != null);
        schedule.Periods.Where(p => p.DayOfWeek == DayOfWeek.Saturday)
            .Select(p => (p.Sequence, p.Name, p.ExpectedTime))
            .Should().Equal((1, "Entrada", new TimeOnly(8, 0)), (2, "Saída", new TimeOnly(12, 0)));
    }

    [Fact]
    public void Create_ShouldThrow_WhenOwnerIsBothPositionAndMember()
    {
        var act = () => ScheduleFactory.Create(Weekly(), COMPANY, ATENDENTE, 12, TODAY, OWNER_USER, NOW);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void ToInfo_ShouldExpandWeeklyScheduleByWorkDay_WhenModeIsWeekly()
    {
        var info = ScheduleFactory.ToInfo(ScheduleFactory.Create(Weekly(), COMPANY, ATENDENTE, null, TODAY, OWNER_USER, NOW));

        info.Mode.Should().Be("weekly");
        info.EffectiveFrom.Should().Be(TODAY);
        info.WeeklyMinutes.Should().Be(2640);
        info.Days.Select(d => d.DayOfWeek).Should().Equal(1, 2, 3, 4, 5);
        info.Days.Should().OnlyContain(d => d.DailyMinutes == 528
            && d.Periods.Select(p => p.Name).SequenceEqual(new[] { "Entrada", "Pausa", "Retorno", "Saída" }));
        info.Days[0].Periods[3].ExpectedTime.Should().Be(new TimeOnly(17, 48));
    }

    [Fact]
    public void ToInfo_ShouldKeepEachDayOwnPeriods_WhenModeIsDaily()
    {
        var info = ScheduleFactory.ToInfo(ScheduleFactory.Create(Daily(), COMPANY, ATENDENTE, null, TODAY, OWNER_USER, NOW));

        info.Mode.Should().Be("daily");
        var saturday = info.Days.Single(d => d.DayOfWeek == 6);
        saturday.DailyMinutes.Should().Be(240);
        saturday.Periods.Select(p => p.ExpectedTime).Should().Equal(new TimeOnly(8, 0), new TimeOnly(12, 0));
        info.Days.Single(d => d.DayOfWeek == 1).Periods.Should().OnlyContain(p => p.ExpectedTime == null);
    }

    [Fact]
    public void ScheduleInput_ShouldDeserializeContractExample_WhenUsingApiJsonOptions()
    {
        const string json = """
            { "mode": "daily", "effectiveFrom": "2026-12-01", "weeklyMinutes": 2640,
              "days": [ { "dayOfWeek": 6, "dailyMinutes": 240,
                          "periods": [ { "name": "Entrada", "expectedTime": "08:00" }, { "name": "Saída", "expectedTime": null } ] } ] }
            """;
        var options = new System.Text.Json.JsonSerializerOptions().ConfigurePontuaJson();

        var input = System.Text.Json.JsonSerializer.Deserialize<ScheduleInput>(json, options)!;
        var output = System.Text.Json.JsonSerializer.Serialize(
            ScheduleFactory.ToInfo(ScheduleFactory.Create(input, COMPANY, ATENDENTE, null, input.EffectiveFrom!.Value, OWNER_USER, NOW)),
            options);

        input.EffectiveFrom.Should().Be(new DateOnly(2026, 12, 1));
        input.Days![0].Periods[0].ExpectedTime.Should().Be(new TimeOnly(8, 0));
        input.Days[0].Periods[1].ExpectedTime.Should().BeNull();
        output.Should().Contain("\"effectiveFrom\":\"2026-12-01\"")
            .And.Contain("\"expectedTime\":\"08:00\"")
            .And.Contain("\"mode\":\"daily\"");
    }

    // ---------------------------------------------------------------- PositionService

    [Fact]
    public async Task CreateAsync_ShouldThrowForbidden_WhenUserIsNotOwner()
    {
        var act = () => _sut.CreateAsync(COMPANY, EMPLOYEE_USER, new PositionInsertInfo { Name = "Atendente", Schedule = Weekly() });

        await act.Should().ThrowAsync<ForbiddenException>();
        _positions.Verify(r => r.InsertAsync(It.IsAny<Position>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_ShouldThrowConflict_WhenNameAlreadyExistsInCompany()
    {
        _positions.Setup(r => r.GetByNameAsync(COMPANY, "Atendente"))
            .ReturnsAsync(new Position { PositionId = ATENDENTE, CompanyId = COMPANY, Name = "Atendente" });

        var act = () => _sut.CreateAsync(COMPANY, OWNER_USER, new PositionInsertInfo { Name = " Atendente ", Schedule = Weekly() });

        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task CreateAsync_ShouldThrowValidation_WhenScheduleIsMissing()
    {
        var act = () => _sut.CreateAsync(COMPANY, OWNER_USER, new PositionInsertInfo { Name = "Atendente" });

        var ex = await act.Should().ThrowAsync<ValidationException>();
        ex.Which.Errors.Should().Contain(e => e.Field == "schedule");
    }

    [Fact]
    public async Task CreateAsync_ShouldInsertPositionAndScheduleEffectiveToday_WhenDataIsValid()
    {
        Schedule? inserted = null;
        _schedules.Setup(r => r.InsertAsync(It.IsAny<Schedule>()))
            .Callback((Schedule s) => inserted = s)
            .ReturnsAsync((Schedule s) => s);

        var info = await _sut.CreateAsync(COMPANY, OWNER_USER,
            new PositionInsertInfo { Name = "Atendente", Schedule = Weekly(effectiveFrom: TODAY.AddDays(10)) });

        info.PositionId.Should().Be(50);
        info.Name.Should().Be("Atendente");
        info.ActiveMembers.Should().Be(0);
        info.CurrentSchedule!.EffectiveFrom.Should().Be(TODAY);
        inserted!.PositionId.Should().Be(50);
        inserted.EffectiveFrom.Should().Be(TODAY);
        _unitOfWork.Verify(u => u.CommitAsync(), Times.Once);
    }

    [Fact]
    public async Task UpdateAsync_ShouldThrowConflict_WhenAnotherPositionHasTheName()
    {
        _positions.Setup(r => r.ExistsNameAsync(COMPANY, "Caixa", ATENDENTE)).ReturnsAsync(true);

        var act = () => _sut.UpdateAsync(COMPANY, OWNER_USER, ATENDENTE, new PositionUpdateInfo { Name = "Caixa" });

        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task UpdateAsync_ShouldThrowNotFound_WhenPositionBelongsToAnotherCompany()
    {
        var act = () => _sut.UpdateAsync(COMPANY, OWNER_USER, 777, new PositionUpdateInfo { Name = "Novo" });

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task SaveScheduleAsync_ShouldThrowBusinessRule_WhenEffectiveFromIsInThePast()
    {
        var act = () => _sut.SaveScheduleAsync(COMPANY, OWNER_USER, ATENDENTE, Weekly(effectiveFrom: TODAY.AddDays(-1)));

        await act.Should().ThrowAsync<BusinessRuleException>();
        _schedules.Verify(r => r.InsertAsync(It.IsAny<Schedule>()), Times.Never);
    }

    [Fact]
    public async Task SaveScheduleAsync_ShouldThrowForbidden_WhenUserIsNotOwner()
    {
        var act = () => _sut.SaveScheduleAsync(COMPANY, EMPLOYEE_USER, ATENDENTE, Weekly());

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task SaveScheduleAsync_ShouldInsertNewVersionWithoutTouchingCurrent_WhenEffectiveFromIsFuture()
    {
        var future = TODAY.AddDays(6);

        var info = await _sut.SaveScheduleAsync(COMPANY, OWNER_USER, ATENDENTE, Weekly(effectiveFrom: future));

        info.EffectiveFrom.Should().Be(future);
        _schedules.Verify(r => r.DeleteAsync(It.IsAny<long>()), Times.Never);
        _schedules.Verify(r => r.InsertAsync(It.Is<Schedule>(s => s.EffectiveFrom == future && s.PositionId == ATENDENTE)), Times.Once);
        _unitOfWork.Verify(u => u.CommitAsync(), Times.Once);
    }

    [Fact]
    public async Task SaveScheduleAsync_ShouldReplaceVersion_WhenSameFutureDateAlreadyExists()
    {
        var future = TODAY.AddDays(6);
        _schedules.Setup(r => r.GetByPositionAndDateAsync(ATENDENTE, future)).ReturnsAsync(Version(77, ATENDENTE, future));

        var input = Daily();
        input.EffectiveFrom = future;

        var info = await _sut.SaveScheduleAsync(COMPANY, OWNER_USER, ATENDENTE, input);

        info.Mode.Should().Be("daily");
        _schedules.Verify(r => r.DeleteAsync(77), Times.Once);
        _schedules.Verify(r => r.InsertAsync(It.Is<Schedule>(s => s.EffectiveFrom == future)), Times.Once);
    }

    [Fact]
    public async Task SaveScheduleAsync_ShouldUseToday_WhenEffectiveFromIsOmitted()
    {
        var info = await _sut.SaveScheduleAsync(COMPANY, OWNER_USER, ATENDENTE, Weekly(effectiveFrom: null));

        info.EffectiveFrom.Should().Be(TODAY);
    }

    [Fact]
    public async Task DeleteAsync_ShouldThrowBusinessRule_WhenPositionHasActiveMembers()
    {
        var act = () => _sut.DeleteAsync(COMPANY, OWNER_USER, ATENDENTE);

        await act.Should().ThrowAsync<BusinessRuleException>();
        _positions.Verify(r => r.DeleteAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task DeleteAsync_ShouldThrowConflictSuggestingArchive_WhenPositionHadMembersButHasNoActiveOnes()
    {
        _positions.Setup(r => r.GetByIdAsync(COMPANY, 60)).ReturnsAsync(new Position { PositionId = 60, CompanyId = COMPANY, Name = "Antigo" });
        _positions.Setup(r => r.HasMemberHistoryAsync(60)).ReturnsAsync(true);

        var act = () => _sut.DeleteAsync(COMPANY, OWNER_USER, 60);

        (await act.Should().ThrowAsync<ConflictException>()).Which.Message
            .Should().Be("Este cargo já teve colaboradores e não pode ser excluído. Arquive-o para tirá-lo do limite.");
        _positions.Verify(r => r.DeleteAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task DeleteAsync_ShouldDeletePositionInATransaction_WhenItNeverHadMembersEvenWithInvitations()
    {
        // Convites (de qualquer status) não geram histórico de pessoa: o repositório os remove junto com as jornadas (R-12).
        _positions.Setup(r => r.GetByIdAsync(COMPANY, 60)).ReturnsAsync(new Position { PositionId = 60, CompanyId = COMPANY, Name = "Novo" });
        _positions.Setup(r => r.HasMemberHistoryAsync(60)).ReturnsAsync(false);

        await _sut.DeleteAsync(COMPANY, OWNER_USER, 60);

        _positions.Verify(r => r.DeleteAsync(60), Times.Once);
        _unitOfWork.Verify(u => u.BeginTransactionAsync(), Times.Once);
        _unitOfWork.Verify(u => u.CommitAsync(), Times.Once);
    }

    [Fact]
    public async Task DeleteAsync_ShouldThrowForbidden_WhenUserIsNotOwner()
    {
        var act = () => _sut.DeleteAsync(COMPANY, EMPLOYEE_USER, ATENDENTE);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task GetAsync_ShouldReturnCurrentScheduleAndFullHistory_WhenFutureVersionExists()
    {
        _schedules.Setup(r => r.ListByPositionsAsync(It.IsAny<IEnumerable<long>>())).ReturnsAsync(new List<Schedule>
        {
            Version(1, ATENDENTE, TODAY.AddDays(-30), dailyMinutes: 480),
            Version(2, ATENDENTE, TODAY.AddDays(-5), dailyMinutes: 500),
            Version(3, ATENDENTE, TODAY.AddDays(5), dailyMinutes: 528)
        });

        var info = await _sut.GetAsync(COMPANY, EMPLOYEE_USER, ATENDENTE);

        info.CurrentSchedule!.ScheduleId.Should().Be(2);
        info.ScheduleHistory!.Select(s => s.ScheduleId).Should().Equal(3, 2, 1);
        info.ActiveMembers.Should().Be(1);
    }

    [Fact]
    public async Task ListAsync_ShouldCountOnlyActiveMembersByPositionInEffectToday_WhenMembersChangePosition()
    {
        _positions.Setup(r => r.ListByCompanyAsync(COMPANY)).ReturnsAsync(new List<Position>
        {
            new() { PositionId = ATENDENTE, CompanyId = COMPANY, Name = "Atendente" },
            new() { PositionId = CAIXA, CompanyId = COMPANY, Name = "Caixa" }
        });
        _schedules.Setup(r => r.ListByPositionsAsync(It.IsAny<IEnumerable<long>>())).ReturnsAsync(new List<Schedule>
        {
            Version(1, ATENDENTE, TODAY.AddDays(-30)),
            Version(2, CAIXA, TODAY.AddDays(-30))
        });

        var list = await _sut.ListAsync(COMPANY, EMPLOYEE_USER);

        list.Should().HaveCount(2);
        list.Single(p => p.PositionId == ATENDENTE).ActiveMembers.Should().Be(1);
        list.Single(p => p.PositionId == CAIXA).ActiveMembers.Should().Be(1);
        list.Should().OnlyContain(p => p.CurrentSchedule != null && p.ScheduleHistory == null);
    }

    // ---------------------------------------------------------------- Cargo sem ponto (003, US1)

    [Fact]
    public async Task ScheduleInputValidator_ShouldOnlyRequireEffectiveFrom_WhenRecordsPunchesIsFalse()
    {
        var result = await _scheduleValidator.ValidateAsync(new ScheduleInput { RecordsPunches = false, EffectiveFrom = TODAY });

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void ScheduleInput_ShouldDefaultRecordsPunchesToTrue_WhenOmittedInJson()
    {
        var options = new System.Text.Json.JsonSerializerOptions().ConfigurePontuaJson();

        var omitted = System.Text.Json.JsonSerializer.Deserialize<ScheduleInput>("""{ "mode": "weekly" }""", options)!;
        var noPunch = System.Text.Json.JsonSerializer.Deserialize<ScheduleInput>(
            """{ "recordsPunches": false, "effectiveFrom": "2026-12-02" }""", options)!;

        omitted.RecordsPunches.Should().BeTrue();
        noPunch.RecordsPunches.Should().BeFalse();
        noPunch.EffectiveFrom.Should().Be(new DateOnly(2026, 12, 2));
    }

    [Fact]
    public void Create_ShouldBuildNoPunchVersion_WhenRecordsPunchesIsFalse()
    {
        var schedule = ScheduleFactory.Create(new ScheduleInput { RecordsPunches = false, Mode = "daily", WeeklyMinutes = 99 },
            COMPANY, ATENDENTE, null, TODAY, OWNER_USER, NOW);

        schedule.RecordsPunches.Should().BeFalse();
        schedule.WeeklyMinutes.Should().Be(0);
        schedule.Mode.Should().Be(ScheduleMode.Weekly);
        schedule.Days.Should().BeEmpty();
        schedule.Periods.Should().BeEmpty();
        ScheduleFactory.ToInfo(schedule).RecordsPunches.Should().BeFalse();
    }

    [Fact]
    public void Create_ShouldThrow_WhenMemberScheduleDoesNotRecordPunches()
    {
        var act = () => ScheduleFactory.Create(new ScheduleInput { RecordsPunches = false }, COMPANY, null, 15, TODAY, OWNER_USER, NOW);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task CreateAsync_ShouldCreateNoPunchPosition_WhenScheduleRecordsPunchesIsFalse()
    {
        Schedule? inserted = null;
        _schedules.Setup(r => r.InsertAsync(It.IsAny<Schedule>())).ReturnsAsync((Schedule s) =>
        {
            s.ScheduleId = 90;
            inserted = s;
            return s;
        });

        var info = await _sut.CreateAsync(COMPANY, OWNER_USER,
            new PositionInsertInfo { Name = "Diretoria", Schedule = new ScheduleInput { RecordsPunches = false } });

        info.RecordsPunches.Should().BeFalse();
        info.CurrentSchedule!.RecordsPunches.Should().BeFalse();
        info.CurrentSchedule.Days.Should().BeEmpty();
        inserted!.EffectiveFrom.Should().Be(TODAY);
        inserted.WeeklyMinutes.Should().Be(0);
    }

    [Fact]
    public async Task SaveScheduleAsync_ShouldStoreNoPunchVersionWithEffectiveDate()
    {
        Schedule? inserted = null;
        _schedules.Setup(r => r.InsertAsync(It.IsAny<Schedule>())).ReturnsAsync((Schedule s) =>
        {
            s.ScheduleId = 91;
            inserted = s;
            return s;
        });

        var info = await _sut.SaveScheduleAsync(COMPANY, OWNER_USER, ATENDENTE,
            new ScheduleInput { RecordsPunches = false, EffectiveFrom = TODAY.AddDays(3) });

        info.RecordsPunches.Should().BeFalse();
        info.EffectiveFrom.Should().Be(TODAY.AddDays(3));
        inserted!.RecordsPunches.Should().BeFalse();
        inserted.PositionId.Should().Be(ATENDENTE);
    }

    [Fact]
    public async Task GetAsync_ShouldReportRecordsPunchesOfVersionInEffectToday()
    {
        var noPunchToday = ScheduleFactory.NoPunch(COMPANY, ATENDENTE, TODAY, OWNER_USER, NOW);
        noPunchToday.ScheduleId = 4;
        var backTomorrow = Version(5, ATENDENTE, TODAY.AddDays(1));
        _schedules.Setup(r => r.ListByPositionsAsync(It.IsAny<IEnumerable<long>>())).ReturnsAsync(new List<Schedule>
        {
            Version(1, ATENDENTE, TODAY.AddDays(-30)), noPunchToday, backTomorrow
        });

        var info = await _sut.GetAsync(COMPANY, EMPLOYEE_USER, ATENDENTE);

        info.RecordsPunches.Should().BeFalse();
        info.CurrentSchedule!.ScheduleId.Should().Be(4);
        info.ScheduleHistory!.Select(s => s.RecordsPunches).Should().Equal(true, false, true);
    }

    // ---------------------------------------------------------------- Limite de cargos (004, adendo)

    private static readonly DateTime ARCHIVED_UTC = new(2026, 11, 20, 2, 0, 0, DateTimeKind.Utc); // 19/11 23:00 em SP
    private const long ANTIGO = 60;

    private Position SetupArchived(long positionId = ANTIGO, string name = "Antigo")
    {
        var position = new Position
        {
            PositionId = positionId, CompanyId = COMPANY, Name = name, ArchivedAt = ARCHIVED_UTC, ArchivedByUserId = OWNER_USER
        };
        _positions.Setup(r => r.GetByIdAsync(COMPANY, positionId)).ReturnsAsync(position);
        return position;
    }

    private Position SetupUnused(long positionId = ANTIGO, string name = "Antigo")
    {
        var position = new Position { PositionId = positionId, CompanyId = COMPANY, Name = name };
        _positions.Setup(r => r.GetByIdAsync(COMPANY, positionId)).ReturnsAsync(position);
        return position;
    }

    [Fact]
    public async Task CreateAsync_ShouldCheckThePlanLimitInsideTheTransaction_BeforeInserting()
    {
        var order = new List<string>();
        _unitOfWork.Setup(u => u.BeginTransactionAsync()).Callback(() => order.Add("begin")).Returns(Task.CompletedTask);
        _planLimitGuard.Setup(g => g.EnsureCanAddPositionAsync(COMPANY)).Callback(() => order.Add("guard")).Returns(Task.CompletedTask);
        _positions.Setup(r => r.InsertAsync(It.IsAny<Position>())).Callback(() => order.Add("insert"))
            .ReturnsAsync((Position p) => { p.PositionId = 50; return p; });

        await _sut.CreateAsync(COMPANY, OWNER_USER, new PositionInsertInfo { Name = "Repositor", Schedule = Weekly() });

        order.Should().Equal("begin", "guard", "insert");
    }

    [Fact]
    public async Task CreateAsync_ShouldRefuseWithPlanCode_WhenPositionLimitIsReached()
    {
        _planLimitGuard.Setup(g => g.EnsureCanAddPositionAsync(COMPANY)).ThrowsAsync(
            new PlanLimitException(PlanLimitException.PLAN_LIMIT_POSITIONS, "Seu plano permite até 3 cargos."));

        var act = () => _sut.CreateAsync(COMPANY, OWNER_USER, new PositionInsertInfo { Name = "Repositor", Schedule = Weekly() });

        var error = (await act.Should().ThrowAsync<PlanLimitException>()).Which;
        error.Code.Should().Be("plan_limit_positions");
        error.Message.Should().Be("Seu plano permite até 3 cargos.");
        _positions.Verify(r => r.InsertAsync(It.IsAny<Position>()), Times.Never);
        _unitOfWork.Verify(u => u.RollbackAsync(), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_ShouldThrowConflictSuggestingUnarchive_WhenNameBelongsToAnArchivedPosition()
    {
        _positions.Setup(r => r.GetByNameAsync(COMPANY, "antigo")).ReturnsAsync(new Position
        {
            PositionId = ANTIGO, CompanyId = COMPANY, Name = "Antigo", ArchivedAt = ARCHIVED_UTC
        });

        var act = () => _sut.CreateAsync(COMPANY, OWNER_USER, new PositionInsertInfo { Name = "antigo", Schedule = Weekly() });

        (await act.Should().ThrowAsync<ConflictException>()).Which.Message
            .Should().Be(PositionService.DUPLICATE_ARCHIVED_NAME_MESSAGE);
        _planLimitGuard.Verify(g => g.EnsureCanAddPositionAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAndSaveSchedule_ShouldStillBeAllowed_WhenCompanyIsAtTheLimit()
    {
        // FR-007a: editar nome e jornada não passa pelo limite.
        await _sut.UpdateAsync(COMPANY, OWNER_USER, ATENDENTE, new PositionUpdateInfo { Name = "Atendente de balcão" });
        await _sut.SaveScheduleAsync(COMPANY, OWNER_USER, ATENDENTE, Weekly(TODAY.AddDays(2)));

        _planLimitGuard.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task DeleteAsync_ShouldThrowBusinessRule_WhenPositionHasActiveMembers_EvenWithoutCheckingHistory()
    {
        var act = () => _sut.DeleteAsync(COMPANY, OWNER_USER, ATENDENTE);

        (await act.Should().ThrowAsync<BusinessRuleException>()).Which.Message.Should().Be(PositionService.HAS_ACTIVE_MEMBERS_MESSAGE);
        _positions.Verify(r => r.HasMemberHistoryAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task DeleteAsync_ShouldDeleteArchivedPosition_WhenItNeverHadMembers()
    {
        SetupArchived();
        _positions.Setup(r => r.HasMemberHistoryAsync(ANTIGO)).ReturnsAsync(false);

        await _sut.DeleteAsync(COMPANY, OWNER_USER, ANTIGO);

        _positions.Verify(r => r.DeleteAsync(ANTIGO), Times.Once);
    }

    [Fact]
    public async Task ArchiveAsync_ShouldThrowBusinessRule_WhenAMemberHasThePositionToday()
    {
        var act = () => _sut.ArchiveAsync(COMPANY, OWNER_USER, CAIXA);

        (await act.Should().ThrowAsync<BusinessRuleException>()).Which.Message
            .Should().Be("Este cargo tem colaboradores. Troque o cargo deles antes de arquivar.");
        _positions.Verify(r => r.UpdateAsync(It.IsAny<Position>()), Times.Never);
    }

    [Fact]
    public async Task ArchiveAsync_ShouldThrowBusinessRule_WhenAMemberIsScheduledToJoinThePosition()
    {
        // Membro 14 passa para "Futuro" amanhã: hoje ninguém está no cargo, mas o vínculo agendado bloqueia.
        const long FUTURO = 42;
        SetupUnused(FUTURO, "Futuro");
        var history = new List<MemberPosition>
        {
            new() { MemberId = 12, PositionId = ATENDENTE, EffectiveFrom = TODAY.AddDays(-30) },
            new() { MemberId = 14, PositionId = CAIXA, EffectiveFrom = TODAY.AddDays(-30) },
            new() { MemberId = 14, PositionId = FUTURO, EffectiveFrom = TODAY.AddDays(5) }
        };
        _members.Setup(r => r.ListPositionHistoryAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((IEnumerable<long> ids) => history.Where(mp => ids.Contains(mp.MemberId)).ToList());

        var act = () => _sut.ArchiveAsync(COMPANY, OWNER_USER, FUTURO);

        await act.Should().ThrowAsync<BusinessRuleException>();
    }

    [Fact]
    public async Task ArchiveAsync_ShouldArchiveAndRevokeActiveInvitations_WhenOnlyFormerMembersHadThePosition()
    {
        // Membro 15 (desativado) esteve no cargo; ninguém ativo está nele hoje nem no futuro.
        var position = SetupUnused();
        var history = new List<MemberPosition>
        {
            new() { MemberId = 12, PositionId = ANTIGO, EffectiveFrom = TODAY.AddDays(-60) },
            new() { MemberId = 12, PositionId = ATENDENTE, EffectiveFrom = TODAY.AddDays(-30) },
            new() { MemberId = 15, PositionId = ANTIGO, EffectiveFrom = TODAY.AddDays(-30) }
        };
        _members.Setup(r => r.ListPositionHistoryAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((IEnumerable<long> ids) => history.Where(mp => ids.Contains(mp.MemberId)).ToList());
        _invitations.Setup(r => r.RevokeActiveByPositionAsync(ANTIGO, NOW)).ReturnsAsync(2);

        await _sut.ArchiveAsync(COMPANY, OWNER_USER, ANTIGO);

        position.ArchivedAt.Should().Be(NOW);
        position.ArchivedByUserId.Should().Be(OWNER_USER);
        _positions.Verify(r => r.UpdateAsync(position), Times.Once);
        _invitations.Verify(r => r.RevokeActiveByPositionAsync(ANTIGO, NOW), Times.Once);
        _unitOfWork.Verify(u => u.CommitAsync(), Times.Once);
    }

    [Fact]
    public async Task ArchiveAsync_ShouldDoNothing_WhenPositionIsAlreadyArchived()
    {
        var position = SetupArchived();

        await _sut.ArchiveAsync(COMPANY, OWNER_USER, ANTIGO);

        position.ArchivedAt.Should().Be(ARCHIVED_UTC);
        _positions.Verify(r => r.UpdateAsync(It.IsAny<Position>()), Times.Never);
        _invitations.Verify(r => r.RevokeActiveByPositionAsync(It.IsAny<long>(), It.IsAny<DateTime>()), Times.Never);
    }

    [Fact]
    public async Task ArchiveAndUnarchive_ShouldThrowForbidden_WhenUserIsNotOwner()
    {
        var archive = () => _sut.ArchiveAsync(COMPANY, EMPLOYEE_USER, ATENDENTE);
        var unarchive = () => _sut.UnarchiveAsync(COMPANY, EMPLOYEE_USER, ATENDENTE);

        await archive.Should().ThrowAsync<ForbiddenException>();
        await unarchive.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task UnarchiveAsync_ShouldClearArchiveThroughTheGuard()
    {
        var position = SetupArchived();

        await _sut.UnarchiveAsync(COMPANY, OWNER_USER, ANTIGO);

        position.ArchivedAt.Should().BeNull();
        position.ArchivedByUserId.Should().BeNull();
        _planLimitGuard.Verify(g => g.EnsureCanAddPositionAsync(COMPANY), Times.Once);
        _positions.Verify(r => r.UpdateAsync(position), Times.Once);
        _unitOfWork.Verify(u => u.CommitAsync(), Times.Once);
    }

    [Fact]
    public async Task UnarchiveAsync_ShouldRefuseWithPlanCode_WhenThereIsNoRoomInTheLimit()
    {
        var position = SetupArchived();
        _planLimitGuard.Setup(g => g.EnsureCanAddPositionAsync(COMPANY)).ThrowsAsync(
            new PlanLimitException(PlanLimitException.PLAN_LIMIT_POSITIONS, "Seu plano permite até 3 cargos."));

        var act = () => _sut.UnarchiveAsync(COMPANY, OWNER_USER, ANTIGO);

        (await act.Should().ThrowAsync<PlanLimitException>()).Which.Code.Should().Be("plan_limit_positions");
        position.ArchivedAt.Should().Be(ARCHIVED_UTC);
        _positions.Verify(r => r.UpdateAsync(It.IsAny<Position>()), Times.Never);
        _unitOfWork.Verify(u => u.RollbackAsync(), Times.Once);
    }

    [Fact]
    public async Task UnarchiveAsync_ShouldDoNothing_WhenPositionIsActive()
    {
        await _sut.UnarchiveAsync(COMPANY, OWNER_USER, ATENDENTE);

        _planLimitGuard.VerifyNoOtherCalls();
        _positions.Verify(r => r.UpdateAsync(It.IsAny<Position>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_ShouldRefuse_WhenPositionIsArchived()
    {
        SetupArchived();

        var act = () => _sut.UpdateAsync(COMPANY, OWNER_USER, ANTIGO, new PositionUpdateInfo { Name = "Outro" });

        var error = (await act.Should().ThrowAsync<PositionArchivedException>()).Which;
        error.Message.Should().Be("Este cargo está arquivado.");
        error.Code.Should().Be("position_archived");
        error.Should().NotBeOfType<PlanLimitException>();
        _positions.Verify(r => r.UpdateAsync(It.IsAny<Position>()), Times.Never);
    }

    [Fact]
    public async Task SaveScheduleAsync_ShouldRefuse_WhenPositionIsArchived()
    {
        SetupArchived();

        var act = () => _sut.SaveScheduleAsync(COMPANY, OWNER_USER, ANTIGO, Weekly(TODAY.AddDays(1)));

        var error = (await act.Should().ThrowAsync<PositionArchivedException>()).Which;
        error.Message.Should().Be("Este cargo está arquivado.");
        error.Code.Should().Be("position_archived");
        _schedules.Verify(r => r.InsertAsync(It.IsAny<Schedule>()), Times.Never);
    }

    [Theory]
    [InlineData(null, new long[] { ATENDENTE, CAIXA })]
    [InlineData("", new long[] { ATENDENTE, CAIXA })]
    [InlineData("active", new long[] { ATENDENTE, CAIXA })]
    [InlineData("ARCHIVED", new long[] { ANTIGO })]
    [InlineData("all", new long[] { ATENDENTE, ANTIGO, CAIXA })]
    public async Task ListAsync_ShouldFilterByStatus_DefaultingToActive(string? status, long[] expected)
    {
        _positions.Setup(r => r.ListByCompanyAsync(COMPANY)).ReturnsAsync(new List<Position>
        {
            new() { PositionId = ATENDENTE, CompanyId = COMPANY, Name = "Atendente" },
            new() { PositionId = ANTIGO, CompanyId = COMPANY, Name = "Antigo", ArchivedAt = ARCHIVED_UTC },
            new() { PositionId = CAIXA, CompanyId = COMPANY, Name = "Caixa" }
        });

        var list = await _sut.ListAsync(COMPANY, EMPLOYEE_USER, status);

        list.Select(p => p.PositionId).Should().BeEquivalentTo(expected);
    }

    [Fact]
    public async Task ListAsync_ShouldExposeArchivedAtAsLocalDate_AndNullForActive()
    {
        _positions.Setup(r => r.ListByCompanyAsync(COMPANY)).ReturnsAsync(new List<Position>
        {
            new() { PositionId = ATENDENTE, CompanyId = COMPANY, Name = "Atendente" },
            new() { PositionId = ANTIGO, CompanyId = COMPANY, Name = "Antigo", ArchivedAt = ARCHIVED_UTC }
        });

        var list = await _sut.ListAsync(COMPANY, OWNER_USER, "all");

        list.Single(p => p.PositionId == ANTIGO).ArchivedAt.Should().Be(new DateOnly(2026, 11, 19), "02:00 UTC = 23:00 do dia anterior em São Paulo");
        list.Single(p => p.PositionId == ATENDENTE).ArchivedAt.Should().BeNull();
    }

    [Fact]
    public async Task ListAsync_ShouldThrowValidation_WhenStatusIsUnknown()
    {
        var act = () => _sut.ListAsync(COMPANY, OWNER_USER, "deleted");

        (await act.Should().ThrowAsync<ValidationException>()).Which.Errors.Should().Contain(e => e.Field == "status");
    }

    [Fact]
    public async Task GetAsync_ShouldStillReadArchivedPositionWithHistory()
    {
        SetupArchived();
        _schedules.Setup(r => r.ListByPositionsAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync(new List<Schedule> { Version(1, ANTIGO, TODAY.AddDays(-90)) });

        var info = await _sut.GetAsync(COMPANY, EMPLOYEE_USER, ANTIGO);

        info.Name.Should().Be("Antigo");
        info.ArchivedAt.Should().Be(new DateOnly(2026, 11, 19));
        info.ScheduleHistory.Should().ContainSingle();
    }

    [Fact]
    public void PositionInfo_ShouldAlwaysSerializeArchivedAt()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(
            new[] { new PositionInfo { PositionId = 1, Name = "A" }, new PositionInfo { PositionId = 2, Name = "B", ArchivedAt = new DateOnly(2026, 11, 19) } },
            new System.Text.Json.JsonSerializerOptions().ConfigurePontuaJson());

        json.Should().Contain("\"archivedAt\":null").And.Contain("\"archivedAt\":\"2026-11-19\"");
    }

    [Fact]
    public async Task ListAsync_ShouldExposeHasMemberHistory_WithASingleBatchQuery()
    {
        _positions.Setup(r => r.ListByCompanyAsync(COMPANY)).ReturnsAsync(new List<Position>
        {
            new() { PositionId = ATENDENTE, CompanyId = COMPANY, Name = "Atendente" },
            new() { PositionId = ANTIGO, CompanyId = COMPANY, Name = "Antigo", ArchivedAt = ARCHIVED_UTC },
            new() { PositionId = CAIXA, CompanyId = COMPANY, Name = "Caixa" }
        });
        _positions.Setup(r => r.ListWithMemberHistoryAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync(new HashSet<long> { ATENDENTE, ANTIGO });

        var list = await _sut.ListAsync(COMPANY, OWNER_USER, "all");

        list.Single(p => p.PositionId == ATENDENTE).HasMemberHistory.Should().BeTrue();
        list.Single(p => p.PositionId == ANTIGO).HasMemberHistory.Should().BeTrue();
        list.Single(p => p.PositionId == CAIXA).HasMemberHistory.Should().BeFalse();
        _positions.Verify(r => r.ListWithMemberHistoryAsync(It.IsAny<IEnumerable<long>>()), Times.Once);
        _positions.Verify(r => r.HasMemberHistoryAsync(It.IsAny<long>()), Times.Never);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetAsync_ShouldExposeHasMemberHistory(bool hasHistory)
    {
        SetupArchived();
        _positions.Setup(r => r.HasMemberHistoryAsync(ANTIGO)).ReturnsAsync(hasHistory);

        var info = await _sut.GetAsync(COMPANY, EMPLOYEE_USER, ANTIGO);

        info.HasMemberHistory.Should().Be(hasHistory);
    }

    [Fact]
    public async Task CreateAsync_ShouldReturnHasMemberHistoryFalse()
    {
        var info = await _sut.CreateAsync(COMPANY, OWNER_USER, new PositionInsertInfo { Name = "Repositor", Schedule = Weekly() });

        info.HasMemberHistory.Should().BeFalse();
        info.ArchivedAt.Should().BeNull();
    }

    [Fact]
    public void PositionInfo_ShouldAlwaysSerializeHasMemberHistory()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(new PositionInfo { PositionId = 1, Name = "A" },
            new System.Text.Json.JsonSerializerOptions().ConfigurePontuaJson());

        json.Should().Contain("\"hasMemberHistory\":false");
    }
}
