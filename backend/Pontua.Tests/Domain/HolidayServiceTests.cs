using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.Domain.Validators;
using Pontua.DTO.Holidays;
using Pontua.DTO.Regions;
using Pontua.DTO.Teams;
using Pontua.Infra.Interfaces.Repository;
using Pontua.Tests.Domain.Support;
using ValidationException = Pontua.Domain.Exceptions.ValidationException;

namespace Pontua.Tests.Domain;

/// <summary>
/// Gestão de feriados e regiões (014, T011 e T019): só o responsável (403 para gerente e colaborador), região/equipe
/// da própria empresa, 409 em duplicado (inclusive por índice único na corrida) e ao excluir região em uso, importação
/// dos nacionais idempotente e região da equipe no <c>PUT teams/{id}</c>.
/// </summary>
public class HolidayServiceTests
{
    private static readonly DateTime NOW = new(2026, 11, 25, 18, 0, 0, DateTimeKind.Utc);
    private const string TIME_ZONE = "America/Sao_Paulo";
    private const long COMPANY = 3;
    private const long OTHER_COMPANY = 4;
    private const long ANA_USER = 7;   // responsável
    private const long JOAO_USER = 8;  // gerente de Suporte
    private const long CAIO_USER = 10; // colaborador
    private const long ANA = 12;
    private const long JOAO = 15;
    private const long CAIO = 17;
    private const long SUPORTE = 60;
    private const long ALHEIA = 99;    // equipe de outra empresa

    private readonly Mock<IMemberRepository<Member, MemberPosition>> _members = new();
    private readonly Mock<IScheduleRepository<Schedule>> _schedules = new();
    private readonly Mock<ICompanyRepository<Company>> _companies = new();
    private readonly Mock<IClock> _clock = new();
    private readonly List<Member> _memberStore = new();
    private readonly TeamStore _teams;
    private readonly HolidayStore _store = new();
    private readonly HolidayService _holidays;
    private readonly RegionService _regions;
    private readonly TeamService _teamService;

    public HolidayServiceTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(NOW);
        var companyClock = new CompanyClock(_clock.Object);
        _teams = new TeamStore(() => _memberStore);
        _store.Teams = () => _teams.Teams;
        _companies.Setup(r => r.GetByIdAsync(COMPANY)).ReturnsAsync(new Company
        {
            CompanyId = COMPANY, Name = "Padaria Sol", OwnerUserId = ANA_USER, TimeZone = TIME_ZONE
        });

        AddMember(ANA, ANA_USER, "Ana");
        AddMember(JOAO, JOAO_USER, "João");
        AddMember(CAIO, CAIO_USER, "Caio");
        _members.Setup(r => r.GetByIdAsync(COMPANY, It.IsAny<long>()))
            .ReturnsAsync((long _, long id) => _memberStore.FirstOrDefault(m => m.MemberId == id));
        _members.Setup(r => r.GetByCompanyAndUserAsync(COMPANY, It.IsAny<long>()))
            .ReturnsAsync((long _, long userId) => _memberStore.FirstOrDefault(m => m.UserId == userId));
        _members.Setup(r => r.ListByCompanyAsync(COMPANY)).ReturnsAsync(() => _memberStore.ToList());
        _members.Setup(r => r.ListPositionHistoryAsync(It.IsAny<IEnumerable<long>>())).ReturnsAsync(new List<MemberPosition>());

        _teams.AddTeam(SUPORTE, COMPANY, "Suporte");
        _teams.AddTeam(ALHEIA, OTHER_COMPANY, "De outra empresa");
        _teams.AddManager(SUPORTE, JOAO);
        _teams.AddCollaborator(SUPORTE, CAIO);

        var policy = TestAccessPolicy.Create(_companies.Object, _members.Object, _teams, _schedules, companyClock);
        _holidays = new HolidayService(
            _store.HolidayRepository, _store.RegionRepository, _teams.Object, _companies.Object, policy, companyClock,
            _clock.Object, new HolidayInsertInfoValidator(), new HolidayUpdateInfoValidator(), NullLogger<HolidayService>.Instance);
        _regions = new RegionService(
            _store.RegionRepository, policy, _clock.Object, new RegionInsertInfoValidator(), NullLogger<RegionService>.Instance);

        var users = new Mock<IUserRepository<User>>();
        users.Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<long>>())).ReturnsAsync(new List<User>());
        _teamService = new TeamService(
            _teams.Object, _members.Object, new Mock<IInvitationRepository<Invitation>>().Object, _companies.Object, users.Object,
            new Mock<IUnitOfWork>().Object, policy, new Mock<IPlanLimitGuard>().Object, companyClock, _clock.Object,
            new TeamInsertInfoValidator(), new TeamUpdateInfoValidator(), new TeamMembersAddInfoValidator(),
            new TeamManagerAddInfoValidator(), NullLogger<TeamService>.Instance, _store.RegionRepository);
    }

    private void AddMember(long memberId, long userId, string name) => _memberStore.Add(new Member
    {
        MemberId = memberId, CompanyId = COMPANY, UserId = userId, Status = MemberStatus.Active,
        ActiveSince = new DateOnly(2026, 1, 1), User = new User { UserId = userId, Name = name }
    });

    private static HolidayInsertInfo Company(string date, string name = "Feriado") =>
        new() { Date = DateOnly.Parse(date), Name = name, Scope = "company" };

    // ---------- Permissão (FR-009) ----------

    public static IEnumerable<object[]> NonOwners() => new[] { new object[] { JOAO_USER }, new object[] { CAIO_USER } };

    [Theory]
    [MemberData(nameof(NonOwners))]
    public async Task Management_ShouldBeForbidden_ForManagersAndCollaborators(long userId)
    {
        var existing = _store.AddCompanyHoliday(COMPANY, new DateOnly(2026, 12, 24), "Véspera");

        await FluentActions.Awaiting(() => _holidays.ListAsync(COMPANY, userId, 2026)).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => _holidays.CreateAsync(COMPANY, userId, Company("2026-12-31"))).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => _holidays.RenameAsync(COMPANY, userId, existing.HolidayId, new HolidayUpdateInfo { Name = "X" }))
            .Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => _holidays.DeleteAsync(COMPANY, userId, existing.HolidayId)).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => _holidays.ImportNationalAsync(COMPANY, userId, 2026)).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => _regions.ListAsync(COMPANY, userId)).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => _regions.CreateAsync(COMPANY, userId, new RegionInsertInfo { Name = "Sul" }))
            .Should().ThrowAsync<ForbiddenException>();
        _store.Holidays.Should().ContainSingle();
    }

    // ---------- Feriados (US1) ----------

    [Fact]
    public async Task Create_ShouldStoreCompanyHoliday_AndListItByYearInDateOrder()
    {
        var created = await _holidays.CreateAsync(COMPANY, ANA_USER, Company("2026-12-24", "  Véspera de Natal "));
        await _holidays.CreateAsync(COMPANY, ANA_USER, Company("2026-03-19", "São José"));
        await _holidays.CreateAsync(COMPANY, ANA_USER, Company("2027-01-02", "Emenda"));

        created.Name.Should().Be("Véspera de Natal");
        created.Scope.Should().Be("company");
        created.Region.Should().BeNull();
        created.Team.Should().BeNull();
        created.National.Should().BeFalse();
        _store.Holidays.Single(h => h.HolidayId == created.HolidayId).CreatedByMemberId.Should().Be(ANA);

        var list = await _holidays.ListAsync(COMPANY, ANA_USER, 2026);
        list.Select(h => h.Date).Should().Equal(new DateOnly(2026, 3, 19), new DateOnly(2026, 12, 24));
        (await _holidays.ListAsync(COMPANY, ANA_USER, null)).Should().HaveCount(2, "padrão: ano corrente no fuso da empresa");
    }

    [Fact]
    public async Task Create_ShouldReturnConflict_WhenSameDateAndScope()
    {
        await _holidays.CreateAsync(COMPANY, ANA_USER, Company("2026-12-24"));

        await FluentActions.Awaiting(() => _holidays.CreateAsync(COMPANY, ANA_USER, Company("2026-12-24", "Outro nome")))
            .Should().ThrowAsync<ConflictException>().WithMessage(HolidayService.DUPLICATE_MESSAGE);
    }

    [Fact]
    public async Task Create_ShouldReturnConflict_WhenUniqueIndexIsViolatedConcurrently()
    {
        _store.HolidayMock.Setup(r => r.InsertAsync(It.IsAny<Holiday>()))
            .ThrowsAsync(new UniqueConstraintViolationException("ix_holidays_company_date"));

        await FluentActions.Awaiting(() => _holidays.CreateAsync(COMPANY, ANA_USER, Company("2026-12-24")))
            .Should().ThrowAsync<ConflictException>().WithMessage(HolidayService.DUPLICATE_MESSAGE);
    }

    [Fact]
    public async Task Create_ShouldAllowSameDate_WithDifferentScopes()
    {
        var sul = _store.AddRegion(COMPANY, "Sul");
        await _holidays.CreateAsync(COMPANY, ANA_USER, Company("2026-03-19"));
        var region = await _holidays.CreateAsync(COMPANY, ANA_USER,
            new HolidayInsertInfo { Date = new DateOnly(2026, 3, 19), Name = "São José", Scope = "region", RegionId = sul.RegionId });
        var team = await _holidays.CreateAsync(COMPANY, ANA_USER,
            new HolidayInsertInfo { Date = new DateOnly(2026, 3, 19), Name = "Recesso", Scope = "team", TeamId = SUPORTE });

        region.Region.Should().BeEquivalentTo(new HolidayTargetRef { Id = sul.RegionId, Name = "Sul" });
        team.Team.Should().BeEquivalentTo(new HolidayTargetRef { Id = SUPORTE, Name = "Suporte" });
        _store.Holidays.Should().HaveCount(3);
    }

    public static IEnumerable<object[]> InvalidInputs() => new[]
    {
        new object[] { new HolidayInsertInfo { Date = new DateOnly(2026, 3, 19), Name = "", Scope = "company" }, "name" },
        new object[] { new HolidayInsertInfo { Date = new DateOnly(2026, 3, 19), Name = new string('x', 81), Scope = "company" }, "name" },
        new object[] { new HolidayInsertInfo { Name = "Sem data", Scope = "company" }, "date" },
        new object[] { new HolidayInsertInfo { Date = new DateOnly(2026, 3, 19), Name = "X", Scope = "city" }, "scope" },
        new object[] { new HolidayInsertInfo { Date = new DateOnly(2026, 3, 19), Name = "X", Scope = "region" }, "regionId" },
        new object[] { new HolidayInsertInfo { Date = new DateOnly(2026, 3, 19), Name = "X", Scope = "team" }, "teamId" },
        new object[] { new HolidayInsertInfo { Date = new DateOnly(2026, 3, 19), Name = "X", Scope = "company", TeamId = SUPORTE }, "teamId" },
        new object[] { new HolidayInsertInfo { Date = new DateOnly(2026, 3, 19), Name = "X", Scope = "team", TeamId = SUPORTE, RegionId = 1 }, "regionId" }
    };

    [Theory]
    [MemberData(nameof(InvalidInputs))]
    public async Task Create_ShouldReturnBadRequest_WhenFieldsAreInvalid(HolidayInsertInfo info, string field)
    {
        var ex = await FluentActions.Awaiting(() => _holidays.CreateAsync(COMPANY, ANA_USER, info)).Should().ThrowAsync<ValidationException>();

        ex.Which.Errors.Select(e => e.Field).Should().Contain(field);
        _store.Holidays.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_ShouldReturnBadRequest_WhenRegionOrTeamIsFromAnotherCompany()
    {
        var foreignRegion = _store.AddRegion(OTHER_COMPANY, "Outra");

        (await FluentActions.Awaiting(() => _holidays.CreateAsync(COMPANY, ANA_USER,
                new HolidayInsertInfo { Date = new DateOnly(2026, 3, 19), Name = "X", Scope = "region", RegionId = foreignRegion.RegionId }))
            .Should().ThrowAsync<ValidationException>()).Which.Errors.Single().Field.Should().Be("regionId");
        (await FluentActions.Awaiting(() => _holidays.CreateAsync(COMPANY, ANA_USER,
                new HolidayInsertInfo { Date = new DateOnly(2026, 3, 19), Name = "X", Scope = "team", TeamId = ALHEIA }))
            .Should().ThrowAsync<ValidationException>()).Which.Errors.Single().Field.Should().Be("teamId");
        _store.Holidays.Should().BeEmpty();
    }

    [Fact]
    public async Task Rename_ShouldChangeOnlyTheName_AndDeleteShouldRemove()
    {
        var holiday = _store.AddCompanyHoliday(COMPANY, new DateOnly(2026, 12, 24), "Véspera");

        var renamed = await _holidays.RenameAsync(COMPANY, ANA_USER, holiday.HolidayId, new HolidayUpdateInfo { Name = "Véspera de Natal" });
        renamed.Name.Should().Be("Véspera de Natal");
        renamed.Date.Should().Be(new DateOnly(2026, 12, 24));

        await _holidays.DeleteAsync(COMPANY, ANA_USER, holiday.HolidayId);
        _store.Holidays.Should().BeEmpty();
        await FluentActions.Awaiting(() => _holidays.DeleteAsync(COMPANY, ANA_USER, holiday.HolidayId)).Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Rename_ShouldReturnNotFound_WhenHolidayIsFromAnotherCompany()
    {
        var foreign = _store.AddCompanyHoliday(OTHER_COMPANY, new DateOnly(2026, 12, 24), "Alheio");

        await FluentActions.Awaiting(() => _holidays.RenameAsync(COMPANY, ANA_USER, foreign.HolidayId, new HolidayUpdateInfo { Name = "X" }))
            .Should().ThrowAsync<NotFoundException>();
    }

    // ---------- Importação dos nacionais (US2, T016) ----------

    [Fact]
    public async Task ImportNational_ShouldAddAllNationalHolidaysAsCompanyWide_AndBeIdempotent()
    {
        var first = await _holidays.ImportNationalAsync(COMPANY, ANA_USER, 2026);

        var expected = BrazilNationalHolidays.For(2026);
        first.Added.Should().Be(expected.Count);
        first.Skipped.Should().Be(0);
        var list = await _holidays.ListAsync(COMPANY, ANA_USER, 2026);
        list.Select(h => (h.Date, h.Name)).Should().Equal(expected.Select(n => (n.Date, n.Name)));
        list.Should().OnlyContain(h => h.Scope == "company" && h.National);

        var second = await _holidays.ImportNationalAsync(COMPANY, ANA_USER, 2026);
        second.Added.Should().Be(0);
        second.Skipped.Should().Be(expected.Count);
        _store.Holidays.Should().HaveCount(expected.Count, "importar de novo não duplica");
    }

    [Fact]
    public async Task ImportNational_ShouldAddOnlyMissing_WhenSomeWereRemovedOrAddedByHand()
    {
        await _holidays.ImportNationalAsync(COMPANY, ANA_USER, 2026);
        var christmas = _store.Holidays.Single(h => h.Date == new DateOnly(2026, 12, 25));
        await _holidays.DeleteAsync(COMPANY, ANA_USER, christmas.HolidayId);
        var tiradentes = _store.Holidays.Single(h => h.Date == new DateOnly(2026, 4, 21));
        await _holidays.DeleteAsync(COMPANY, ANA_USER, tiradentes.HolidayId);
        await _holidays.CreateAsync(COMPANY, ANA_USER, Company("2026-04-21", "Tiradentes (manual)"));

        var result = await _holidays.ImportNationalAsync(COMPANY, ANA_USER, 2026);

        result.Added.Should().Be(1, "só o Natal faltava; Tiradentes já tem feriado da empresa na data");
        result.Skipped.Should().Be(BrazilNationalHolidays.For(2026).Count - 1);
        _store.Holidays.Should().ContainSingle(h => h.Date == new DateOnly(2026, 4, 21)).Which.Name.Should().Be("Tiradentes (manual)");
    }

    [Fact]
    public async Task ImportNational_ShouldSkipConcurrentlyInsertedHolidays()
    {
        // A importação em lote perde a corrida para outra que gravou o Natal; refaz um a um sem duplicar.
        var calls = 0;
        _store.HolidayMock.Setup(r => r.InsertManyAsync(It.IsAny<IEnumerable<Holiday>>()))
            .Returns(() =>
            {
                if (calls++ == 0)
                    _store.AddCompanyHoliday(COMPANY, new DateOnly(2026, 12, 25), "Natal");
                throw new UniqueConstraintViolationException("ix_holidays_company_date");
            });

        var result = await _holidays.ImportNationalAsync(COMPANY, ANA_USER, 2026);

        result.Added.Should().Be(BrazilNationalHolidays.For(2026).Count - 1);
        result.Skipped.Should().Be(1);
        _store.Holidays.Should().HaveCount(BrazilNationalHolidays.For(2026).Count);
    }

    [Fact]
    public async Task ImportNational_ShouldRejectYearOutOfRange()
    {
        await FluentActions.Awaiting(() => _holidays.ImportNationalAsync(COMPANY, ANA_USER, 1999))
            .Should().ThrowAsync<ValidationException>();
    }

    // ---------- Regiões (US3, T019) ----------

    [Fact]
    public async Task Regions_ShouldBeCreatedRenamedAndListedWithUsage()
    {
        var sul = await _regions.CreateAsync(COMPANY, ANA_USER, new RegionInsertInfo { Name = " Sul " });
        await _regions.CreateAsync(COMPANY, ANA_USER, new RegionInsertInfo { Name = "Nordeste" });
        _teams.Teams.Single(t => t.TeamId == SUPORTE).RegionId = sul.RegionId;
        _store.AddRegionHoliday(COMPANY, new DateOnly(2026, 3, 19), "São José", sul.RegionId);

        var renamed = await _regions.RenameAsync(COMPANY, ANA_USER, sul.RegionId, new RegionInsertInfo { Name = "Região Sul" });
        renamed.Name.Should().Be("Região Sul");

        var list = await _regions.ListAsync(COMPANY, ANA_USER);
        list.Select(r => r.Name).Should().Equal("Nordeste", "Região Sul");
        list.Single(r => r.RegionId == sul.RegionId).Should().BeEquivalentTo(
            new RegionInfo { RegionId = sul.RegionId, Name = "Região Sul", TeamCount = 1, HolidayCount = 1 });
    }

    [Fact]
    public async Task Regions_ShouldReturnConflict_WhenNameIsDuplicated()
    {
        await _regions.CreateAsync(COMPANY, ANA_USER, new RegionInsertInfo { Name = "Sul" });
        var other = await _regions.CreateAsync(COMPANY, ANA_USER, new RegionInsertInfo { Name = "Norte" });

        await FluentActions.Awaiting(() => _regions.CreateAsync(COMPANY, ANA_USER, new RegionInsertInfo { Name = "SUL" }))
            .Should().ThrowAsync<ConflictException>();
        await FluentActions.Awaiting(() => _regions.RenameAsync(COMPANY, ANA_USER, other.RegionId, new RegionInsertInfo { Name = "sul" }))
            .Should().ThrowAsync<ConflictException>();
        await FluentActions.Awaiting(() => _regions.CreateAsync(COMPANY, ANA_USER, new RegionInsertInfo { Name = " " }))
            .Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task DeleteRegion_ShouldReturnConflictWithCounts_WhenUsedByTeamOrHoliday()
    {
        var sul = _store.AddRegion(COMPANY, "Sul");
        _teams.Teams.Single(t => t.TeamId == SUPORTE).RegionId = sul.RegionId;
        _store.AddRegionHoliday(COMPANY, new DateOnly(2026, 3, 19), "São José", sul.RegionId);

        await FluentActions.Awaiting(() => _regions.DeleteAsync(COMPANY, ANA_USER, sul.RegionId))
            .Should().ThrowAsync<ConflictException>().WithMessage(string.Format(RegionService.IN_USE_MESSAGE, 1, 1));

        _teams.Teams.Single(t => t.TeamId == SUPORTE).RegionId = null;
        _store.Holidays.Clear();
        await _regions.DeleteAsync(COMPANY, ANA_USER, sul.RegionId);
        _store.Regions.Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteRegion_ShouldReturnConflict_WhenForeignKeyIsViolatedConcurrently()
    {
        var sul = _store.AddRegion(COMPANY, "Sul");
        _store.RegionMock.Setup(r => r.DeleteAsync(It.IsAny<Region>()))
            .ThrowsAsync(new ForeignKeyViolationException("fk_region_team"));

        await FluentActions.Awaiting(() => _regions.DeleteAsync(COMPANY, ANA_USER, sul.RegionId))
            .Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task UpdateTeam_ShouldSetKeepAndClearRegion()
    {
        var sul = _store.AddRegion(COMPANY, "Sul");

        var withRegion = await _teamService.RenameAsync(COMPANY, ANA_USER, SUPORTE,
            new TeamUpdateInfo { Name = "Suporte", RegionId = sul.RegionId });
        withRegion.Region.Should().BeEquivalentTo(new RegionRef { RegionId = sul.RegionId, Name = "Sul" });

        var kept = await _teamService.RenameAsync(COMPANY, ANA_USER, SUPORTE, new TeamUpdateInfo { Name = "Suporte Sul" });
        kept.Region!.RegionId.Should().Be(sul.RegionId, "regionId ausente não muda");
        (await _teamService.GetAsync(COMPANY, ANA_USER, SUPORTE)).Region!.Name.Should().Be("Sul");
        (await _teamService.ListAsync(COMPANY, ANA_USER)).Single().Region!.RegionId.Should().Be(sul.RegionId);

        var cleared = await _teamService.RenameAsync(COMPANY, ANA_USER, SUPORTE,
            new TeamUpdateInfo { Name = "Suporte Sul", RegionId = null });
        cleared.Region.Should().BeNull();
    }

    [Fact]
    public async Task UpdateTeam_ShouldReturnBadRequest_WhenRegionIsFromAnotherCompany()
    {
        var foreign = _store.AddRegion(OTHER_COMPANY, "Outra");

        (await FluentActions.Awaiting(() => _teamService.RenameAsync(COMPANY, ANA_USER, SUPORTE,
                new TeamUpdateInfo { Name = "Suporte", RegionId = foreign.RegionId }))
            .Should().ThrowAsync<ValidationException>()).Which.Errors.Single().Field.Should().Be("regionId");
        _teams.Teams.Single(t => t.TeamId == SUPORTE).RegionId.Should().BeNull();
    }

    [Fact]
    public void TeamUpdateInfo_ShouldDistinguishAbsentFromNullRegion_WhenDeserialized()
    {
        var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);

        System.Text.Json.JsonSerializer.Deserialize<TeamUpdateInfo>("""{"name":"A"}""", options)!.HasRegionId.Should().BeFalse();
        var cleared = System.Text.Json.JsonSerializer.Deserialize<TeamUpdateInfo>("""{"name":"A","regionId":null}""", options)!;
        cleared.HasRegionId.Should().BeTrue();
        cleared.RegionId.Should().BeNull();
        System.Text.Json.JsonSerializer.Deserialize<TeamUpdateInfo>("""{"name":"A","regionId":5}""", options)!.RegionId.Should().Be(5);
    }
}
