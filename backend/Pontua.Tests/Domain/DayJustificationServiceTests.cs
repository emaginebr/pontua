using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.Domain.Validators;
using Pontua.DTO.Approvals;
using Pontua.DTO.Common;
using Pontua.DTO.Justifications;
using Pontua.DTO.Punches;
using Pontua.Infra.Interfaces.Repository;
using Pontua.Tests.Domain.Support;

namespace Pontua.Tests.Domain;

/// <summary>
/// Justificativa de dia (012): registro pelo responsável (US1) e pelo próprio membro (US2), análise (US3) e efeito no
/// painel e no histórico, com a <see cref="CompanyAccessPolicy"/> real sobre repositórios em memória.
/// Ana é a responsável; João gerencia Atendimento (e é colaborador dela) com Maria; Pedro está em Caixa, sem gerente.
/// </summary>
public class DayJustificationServiceTests
{
    /// <summary>Quarta-feira, 25/11/2026 15:00 em São Paulo (UTC−3).</summary>
    private static readonly DateTime NOW = new(2026, 11, 25, 18, 0, 0, DateTimeKind.Utc);

    private static readonly DateOnly MON = new(2026, 11, 23);
    private static readonly DateOnly TUE = MON.AddDays(1);
    private static readonly DateOnly WED = MON.AddDays(2);
    private static readonly DateOnly SAT = MON.AddDays(5);
    private const string TIME_ZONE = "America/Sao_Paulo";

    private const long COMPANY = 3;
    private const long ANA_USER = 7;
    private const long JOAO_USER = 8;
    private const long MARIA_USER = 9;
    private const long PEDRO_USER = 10;
    private const long ANA = 12;
    private const long JOAO = 15;
    private const long MARIA = 16;
    private const long PEDRO = 17;
    private const long RESPONSAVEL = 40;
    private const long ATENDENTE = 41;
    private const long CAIXA = 42;
    private const long ATENDIMENTO_TEAM = 60;
    private const long CAIXA_TEAM = 61;

    private readonly Mock<IPunchRepository<Punch, PunchStatusChange>> _punches = new();
    private readonly Mock<IMemberRepository<Member, MemberPosition>> _members = new();
    private readonly Mock<IScheduleRepository<Schedule>> _schedules = new();
    private readonly Mock<ICompanyRepository<Company>> _companies = new();
    private readonly Mock<IClock> _clock = new();

    private readonly List<Member> _memberStore = new();
    private readonly List<MemberPosition> _positionHistory = new();
    private readonly List<Schedule> _scheduleStore = new();
    private readonly TeamStore _teams = new();
    private readonly List<Punch> _store = new();
    private readonly JustificationStore _justifications = new();
    private readonly CompanyClock _companyClock;

    private readonly DayJustificationService _sut;
    private readonly ApprovalService _approvals;
    private readonly PunchService _history;

    public DayJustificationServiceTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(NOW);
        _companyClock = new CompanyClock(_clock.Object);
        _companies.Setup(r => r.GetByIdAsync(COMPANY)).ReturnsAsync(new Company
        {
            CompanyId = COMPANY, Name = "Padaria Sol", OwnerUserId = ANA_USER, TimeZone = TIME_ZONE, ManualRetroDays = 30
        });

        var positions = new Dictionary<long, Position>
        {
            [RESPONSAVEL] = new() { PositionId = RESPONSAVEL, CompanyId = COMPANY, Name = "Responsável" },
            [ATENDENTE] = new() { PositionId = ATENDENTE, CompanyId = COMPANY, Name = "Atendente" },
            [CAIXA] = new() { PositionId = CAIXA, CompanyId = COMPANY, Name = "Caixa" }
        };
        AddMember(ANA, ANA_USER, "Ana Silva", RESPONSAVEL, positions);
        AddMember(JOAO, JOAO_USER, "João Lima", ATENDENTE, positions);
        AddMember(MARIA, MARIA_USER, "Maria Souza", ATENDENTE, positions);
        AddMember(PEDRO, PEDRO_USER, "Pedro Alves", CAIXA, positions);

        _members.Setup(r => r.GetByIdAsync(COMPANY, It.IsAny<long>()))
            .ReturnsAsync((long _, long id) => _memberStore.FirstOrDefault(m => m.MemberId == id));
        _members.Setup(r => r.GetByCompanyAndUserAsync(COMPANY, It.IsAny<long>()))
            .ReturnsAsync((long _, long userId) => _memberStore.FirstOrDefault(m => m.UserId == userId));
        _members.Setup(r => r.ListByCompanyAsync(COMPANY)).ReturnsAsync(() => _memberStore.ToList());
        _teams.AddTeam(ATENDIMENTO_TEAM, COMPANY, "Atendimento");
        _teams.AddTeam(CAIXA_TEAM, COMPANY, "Caixa");
        _teams.AddManager(ATENDIMENTO_TEAM, JOAO);
        _teams.AddCollaborator(ATENDIMENTO_TEAM, JOAO);
        _teams.AddCollaborator(ATENDIMENTO_TEAM, MARIA);
        _teams.AddCollaborator(CAIXA_TEAM, PEDRO);
        _members.Setup(r => r.ListPositionHistoryAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((IEnumerable<long> ids) => _positionHistory.Where(mp => ids.Contains(mp.MemberId)).ToList());
        _members.Setup(r => r.GetPositionIdOnAsync(It.IsAny<long>(), It.IsAny<DateOnly>()))
            .ReturnsAsync((long id, DateOnly date) => _positionHistory
                .Where(mp => mp.MemberId == id && mp.EffectiveFrom <= date)
                .MaxBy(mp => mp.EffectiveFrom)?.PositionId);

        // Jornada padrão (seg–sex, 4 períodos, 480 min) para os três cargos.
        _scheduleStore.AddRange(positions.Keys.Select((id, i) =>
        {
            var schedule = ScheduleFactory.Create(ScheduleFactory.DefaultWeekly(), COMPANY, id, null, new DateOnly(2026, 1, 1), ANA_USER, NOW);
            schedule.ScheduleId = 90 + i;
            return schedule;
        }));
        _schedules.Setup(r => r.ListByMembersAsync(It.IsAny<IEnumerable<long>>())).ReturnsAsync(new List<Schedule>());
        _schedules.Setup(r => r.ListByPositionsAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync((IEnumerable<long> ids) => _scheduleStore.Where(s => ids.Contains(s.PositionId!.Value)).ToList());

        _punches.Setup(r => r.ListByCompanyAsync(COMPANY, It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<IEnumerable<long>?>()))
            .ReturnsAsync((long _, DateOnly start, DateOnly end, IEnumerable<long>? ids) => _store
                .Where(p => p.WorkDate >= start && p.WorkDate <= end && (ids == null || ids.Contains(p.MemberId)))
                .OrderBy(p => p.PunchedAt).ToList());
        _punches.Setup(r => r.ListByMemberAsync(It.IsAny<long>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>()))
            .ReturnsAsync((long id, DateOnly start, DateOnly end) => _store
                .Where(p => p.MemberId == id && p.WorkDate >= start && p.WorkDate <= end).OrderBy(p => p.PunchedAt).ToList());
        _punches.Setup(r => r.ListStatusHistoriesAsync(It.IsAny<IEnumerable<long>>())).ReturnsAsync(new List<PunchStatusChange>());

        var policy = TestAccessPolicy.Create(_companies.Object, _members.Object, _teams, _schedules, _companyClock, () => _scheduleStore);
        _sut = new DayJustificationService(
            _justifications,
            _members.Object,
            _schedules.Object,
            _companies.Object,
            policy,
            new ScheduleResolver(),
            _companyClock,
            _clock.Object,
            new DayJustificationInsertInfoValidator(),
            new ReviewInsertInfoValidator(),
            NullLogger<DayJustificationService>.Instance,
            NoHolidays.Loader);

        var users = new Mock<IUserRepository<User>>();
        users.Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<long>>())).ReturnsAsync(new List<User>());
        _approvals = new ApprovalService(
            _punches.Object, _members.Object, _schedules.Object, _teams.Object, _companies.Object, users.Object,
            new Mock<IUnitOfWork>().Object, policy, new ScheduleResolver(), _companyClock, _clock.Object,
            new ReviewInsertInfoValidator(), NullLogger<ApprovalService>.Instance, _justifications, NoHolidays.Loader);
        _history = new PunchService(
            _punches.Object, _members.Object, _schedules.Object, _companies.Object, users.Object,
            new Mock<INsrAllocator>().Object, new Mock<IUnitOfWork>().Object, policy, new ScheduleResolver(), _companyClock,
            _clock.Object, new OfflinePunchBatchInfoValidator(), new ManualPunchInsertInfoValidator(),
            new Mock<ISubscriptionService>().Object, NullLogger<PunchService>.Instance, _justifications, NoHolidays.Loader);
    }

    private void AddMember(long memberId, long userId, string name, long positionId, Dictionary<long, Position> positions)
    {
        _memberStore.Add(new Member
        {
            MemberId = memberId, CompanyId = COMPANY, UserId = userId, Status = MemberStatus.Active,
            ActiveSince = new DateOnly(2026, 1, 1), User = new User { UserId = userId, Name = name }
        });
        _positionHistory.Add(new MemberPosition
        {
            MemberId = memberId, PositionId = positionId, EffectiveFrom = new DateOnly(2026, 1, 1), Position = positions[positionId]
        });
    }

    private static DayJustificationInsertInfo Info(DateOnly date, string type = "medical", string? note = null) =>
        new() { Date = date, Type = type, Note = note };

    private static DayJustificationInsertInfo Partial(DateOnly date, string? start, string? end) => new()
    {
        Date = date, Type = "medical",
        StartTime = start is null ? null : TimeOnly.Parse(start),
        EndTime = end is null ? null : TimeOnly.Parse(end)
    };

    private async Task<DayRecord> DayAsync(long memberId, DateOnly date) =>
        (await _history.GetDaysAsync(COMPANY, ANA_USER, memberId,
            new DateRangeQuery { Start = date.ToString("yyyy-MM-dd"), End = date.ToString("yyyy-MM-dd") }, DayFilters.ALL)).Single();

    private static PanelQuery Range(DateOnly start, DateOnly end) => new()
    {
        Start = start.ToString("yyyy-MM-dd"), End = end.ToString("yyyy-MM-dd")
    };

    private async Task<PendingPanelMember?> PanelEntryAsync(long userId, long memberId, DateOnly date) =>
        (await _approvals.GetPanelAsync(COMPANY, userId, Range(date, date)))
        .SelectMany(d => d.Members).FirstOrDefault(m => m.MemberId == memberId);

    private Task<List<DayRecord>> IssuesAsync(long memberId) =>
        _history.GetDaysAsync(COMPANY, ANA_USER, memberId,
            new DateRangeQuery { Start = MON.ToString("yyyy-MM-dd"), End = TUE.ToString("yyyy-MM-dd") }, DayFilters.ISSUES);

    // ---------- US1: responsável justifica ----------

    [Fact]
    public async Task CreateForMemberAsync_ShouldBeApproved_WhenOwnerJustifiesCollaborator()
    {
        var result = await _sut.CreateForMemberAsync(COMPANY, ANA_USER, PEDRO, Info(MON, "dayOff", "  Liberado pelo gerente  "));

        result.Status.Should().Be("approved");
        result.Type.Should().Be("dayOff");
        result.Date.Should().Be(MON);
        result.MemberId.Should().Be(PEDRO);
        result.Note.Should().Be("Liberado pelo gerente");
        result.CreatedBy.Should().BeEquivalentTo(new MemberRef { MemberId = ANA, Name = "Ana Silva" });
        result.ReviewedBy!.MemberId.Should().Be(ANA);
        result.CreatedAt.Should().Be(NOW);
        _justifications.Items.Should().ContainSingle(j => j.Status == JustificationStatus.Approved);
    }

    [Fact]
    public async Task CreateForMemberAsync_ShouldBeApproved_WhenManagerJustifiesTeamCollaborator()
    {
        var result = await _sut.CreateForMemberAsync(COMPANY, JOAO_USER, MARIA, Info(MON, "holiday"));

        result.Status.Should().Be("approved");
        result.Type.Should().Be("holiday");
    }

    [Fact]
    public async Task CreateForMemberAsync_ShouldThrowForbidden_WhenManagerOfAnotherTeam()
    {
        var act = () => _sut.CreateForMemberAsync(COMPANY, JOAO_USER, PEDRO, Info(MON));

        await act.Should().ThrowAsync<ForbiddenException>();
        _justifications.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateForMemberAsync_ShouldThrowForbidden_WhenManagerJustifiesHimself()
    {
        var act = () => _sut.CreateForMemberAsync(COMPANY, JOAO_USER, JOAO, Info(MON));

        await act.Should().ThrowAsync<ForbiddenException>().WithMessage(DayJustificationService.OWN_JUSTIFICATION_MESSAGE);
    }

    [Fact]
    public async Task CreateForMemberAsync_ShouldThrowForbidden_WhenCollaboratorJustifiesSomeoneElse()
    {
        var act = () => _sut.CreateForMemberAsync(COMPANY, MARIA_USER, PEDRO, Info(MON));

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task CreateForMemberAsync_ShouldThrowNotFound_WhenMemberDoesNotExist()
    {
        var act = () => _sut.CreateForMemberAsync(COMPANY, ANA_USER, 999, Info(MON));

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task CreateForMemberAsync_ShouldThrowValidation_WhenDayIsNotAWorkDay()
    {
        var act = () => _sut.CreateForMemberAsync(COMPANY, ANA_USER, PEDRO, Info(SAT));

        (await act.Should().ThrowAsync<ValidationException>()).Which.Message.Should().Be(DayJustificationService.NOT_WORK_DAY_MESSAGE);
    }

    [Fact]
    public async Task CreateForMemberAsync_ShouldThrowValidation_WhenPositionDoesNotRecordPunches()
    {
        var caixa = _scheduleStore.Single(s => s.PositionId == CAIXA);
        caixa.RecordsPunches = false;

        var act = () => _sut.CreateForMemberAsync(COMPANY, ANA_USER, PEDRO, Info(MON));

        await act.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task CreateForMemberAsync_ShouldThrowValidation_WhenDateIsBeforeMembership()
    {
        _memberStore.Single(m => m.MemberId == PEDRO).ActiveSince = TUE;

        var act = () => _sut.CreateForMemberAsync(COMPANY, ANA_USER, PEDRO, Info(MON));

        (await act.Should().ThrowAsync<ValidationException>()).Which.Message.Should().Be(DayJustificationService.OUTSIDE_MEMBERSHIP_MESSAGE);
    }

    [Fact]
    public async Task CreateForMemberAsync_ShouldThrowValidation_WhenDateIsAfterDeactivation()
    {
        var pedro = _memberStore.Single(m => m.MemberId == PEDRO);
        pedro.Status = MemberStatus.Inactive;
        pedro.DeactivatedAt = _companyClock.ToUtc(TUE, new TimeOnly(10, 0), TIME_ZONE);

        (await _sut.CreateForMemberAsync(COMPANY, ANA_USER, PEDRO, Info(MON))).Status.Should().Be("approved",
            "o responsável ainda justifica dias em que o colaborador estava ativo");
        var act = () => _sut.CreateForMemberAsync(COMPANY, ANA_USER, PEDRO, Info(TUE));
        await act.Should().ThrowAsync<ValidationException>();
    }

    [Theory]
    [InlineData("vacation")]
    [InlineData(null)]
    [InlineData("Medical")]
    public async Task CreateForMemberAsync_ShouldThrowValidation_WhenTypeIsInvalid(string? type)
    {
        var act = () => _sut.CreateForMemberAsync(COMPANY, ANA_USER, PEDRO, new DayJustificationInsertInfo { Date = MON, Type = type });

        await act.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task CreateForMemberAsync_ShouldThrowValidation_WhenNoteIsTooLong()
    {
        var act = () => _sut.CreateForMemberAsync(COMPANY, ANA_USER, PEDRO, Info(MON, note: new string('x', 501)));

        await act.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task CreateForMemberAsync_ShouldThrowConflict_WhenDayAlreadyHasActiveJustification()
    {
        await _sut.CreateForMemberAsync(COMPANY, ANA_USER, PEDRO, Info(MON));

        var act = () => _sut.CreateForMemberAsync(COMPANY, ANA_USER, PEDRO, Info(MON, "holiday"));

        await act.Should().ThrowAsync<ConflictException>().WithMessage(DayJustificationService.DUPLICATE_MESSAGE);
        _justifications.Items.Should().ContainSingle();
    }

    [Fact]
    public async Task CreateForMemberAsync_ShouldThrowConflict_WhenUniqueIndexRejectsConcurrentInsert()
    {
        _justifications.FailNextInsert = true;

        var act = () => _sut.CreateForMemberAsync(COMPANY, ANA_USER, PEDRO, Info(MON));

        await act.Should().ThrowAsync<ConflictException>().WithMessage(DayJustificationService.DUPLICATE_MESSAGE);
    }

    [Fact]
    public async Task CreateForMemberAsync_ShouldTakeDayOutOfIssuesAndPanel_WhenApproved()
    {
        (await IssuesAsync(PEDRO)).Select(d => d.Date).Should().Equal(MON, TUE);
        (await PanelEntryAsync(ANA_USER, PEDRO, MON))!.Situation.Should().Be("missing");

        await _sut.CreateForMemberAsync(COMPANY, ANA_USER, PEDRO, Info(MON));

        var issues = await IssuesAsync(PEDRO);
        issues.Select(d => d.Date).Should().Equal(TUE);
        (await PanelEntryAsync(ANA_USER, PEDRO, MON)).Should().BeNull();

        var monday = (await _history.GetDaysAsync(COMPANY, ANA_USER, PEDRO,
            new DateRangeQuery { Start = MON.ToString("yyyy-MM-dd"), End = MON.ToString("yyyy-MM-dd") }, DayFilters.ALL)).Single();
        monday.ExpectedMinutes.Should().Be(0);
        monday.Issue.Should().BeNull();
        monday.IsWorkDay.Should().BeTrue();
        monday.Justification!.Status.Should().Be("approved");
        monday.Justification.Type.Should().Be("medical");
    }

    [Fact]
    public async Task RemoveAsync_ShouldBringMissingBack_WhenOwnerRemovesApprovedJustification()
    {
        var created = await _sut.CreateForMemberAsync(COMPANY, ANA_USER, PEDRO, Info(MON));

        var removed = await _sut.RemoveAsync(COMPANY, ANA_USER, created.JustificationId);

        removed.Status.Should().Be("cancelled");
        removed.ReviewedBy!.MemberId.Should().Be(ANA);
        (await PanelEntryAsync(ANA_USER, PEDRO, MON))!.Situation.Should().Be("missing");
        (await IssuesAsync(PEDRO)).Select(d => d.Date).Should().Contain(MON);
        // Cancelada não aparece no dia (só a ativa ou a última recusada).
        (await IssuesAsync(PEDRO)).Single(d => d.Date == MON).Justification.Should().BeNull();
    }

    [Fact]
    public async Task RemoveAsync_ShouldThrowForbidden_WhenManagerOfAnotherTeam()
    {
        var created = await _sut.CreateForMemberAsync(COMPANY, ANA_USER, PEDRO, Info(MON));

        var act = () => _sut.RemoveAsync(COMPANY, JOAO_USER, created.JustificationId);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task RemoveAsync_ShouldThrowForbidden_WhenCollaboratorRemovesApprovedJustificationOfHisOwnDay()
    {
        var created = await _sut.CreateForMemberAsync(COMPANY, JOAO_USER, MARIA, Info(MON));

        var act = () => _sut.RemoveAsync(COMPANY, MARIA_USER, created.JustificationId);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task RemoveAsync_ShouldThrowConflict_WhenAlreadyCancelled()
    {
        var created = await _sut.CreateForMemberAsync(COMPANY, ANA_USER, PEDRO, Info(MON));
        await _sut.RemoveAsync(COMPANY, ANA_USER, created.JustificationId);

        var act = () => _sut.RemoveAsync(COMPANY, ANA_USER, created.JustificationId);

        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task RemoveAsync_ShouldThrowNotFound_WhenJustificationDoesNotExist()
    {
        var act = () => _sut.RemoveAsync(COMPANY, ANA_USER, 12345);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    // ---------- US2: o próprio membro pede ----------

    [Fact]
    public async Task CreateForSelfAsync_ShouldBePending_WhenCollaboratorRequests()
    {
        var result = await _sut.CreateForSelfAsync(COMPANY, MARIA_USER, Info(MON, "medical", "Consulta"));

        result.Status.Should().Be("pending");
        result.MemberId.Should().Be(MARIA);
        result.CreatedBy.MemberId.Should().Be(MARIA);
        result.ReviewedBy.Should().BeNull();
        result.ReviewedAt.Should().BeNull();
    }

    [Fact]
    public async Task CreateForSelfAsync_ShouldBePending_WhenManagerRequestsForHimself()
    {
        (await _sut.CreateForSelfAsync(COMPANY, JOAO_USER, Info(MON))).Status.Should().Be("pending");
    }

    [Fact]
    public async Task CreateForSelfAsync_ShouldBeApproved_WhenOwnerJustifiesHerself()
    {
        var result = await _sut.CreateForSelfAsync(COMPANY, ANA_USER, Info(MON));

        result.Status.Should().Be("approved");
        result.ReviewedBy!.MemberId.Should().Be(ANA);
    }

    [Fact]
    public async Task CreateForSelfAsync_ShouldKeepDayAsPendingInIssues_UntilDecided()
    {
        await _sut.CreateForSelfAsync(COMPANY, MARIA_USER, Info(MON));

        var monday = (await IssuesAsync(MARIA)).Single(d => d.Date == MON);
        monday.Issue.Should().Be(DayIssues.PENDING);
        monday.HasPending.Should().BeTrue();
        monday.ExpectedMinutes.Should().Be(480);
        monday.Justification!.Status.Should().Be("pending");
    }

    [Fact]
    public async Task RemoveAsync_ShouldCancel_WhenAuthorCancelsOwnPendingRequest()
    {
        var created = await _sut.CreateForSelfAsync(COMPANY, MARIA_USER, Info(MON));

        var result = await _sut.RemoveAsync(COMPANY, MARIA_USER, created.JustificationId);

        result.Status.Should().Be("cancelled");
        (await IssuesAsync(MARIA)).Single(d => d.Date == MON).Issue.Should().Be(DayIssues.MISSING);
    }

    [Fact]
    public async Task RemoveAsync_ShouldThrowForbidden_WhenCollaboratorCancelsSomeoneElsesRequest()
    {
        var created = await _sut.CreateForSelfAsync(COMPANY, PEDRO_USER, Info(MON));

        var act = () => _sut.RemoveAsync(COMPANY, MARIA_USER, created.JustificationId);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task RemoveAsync_ShouldLetManagerRemovePendingRequestOfTeamCollaborator()
    {
        var created = await _sut.CreateForSelfAsync(COMPANY, MARIA_USER, Info(MON));

        (await _sut.RemoveAsync(COMPANY, JOAO_USER, created.JustificationId)).Status.Should().Be("cancelled");
    }

    [Fact]
    public async Task CreateForSelfAsync_ShouldAllowNewRequest_WhenPreviousWasRejected()
    {
        var first = await _sut.CreateForSelfAsync(COMPANY, MARIA_USER, Info(MON));
        await _sut.RejectAsync(COMPANY, ANA_USER, first.JustificationId, new ReviewInsertInfo { Note = "Sem atestado" });

        var rejectedDay = (await IssuesAsync(MARIA)).Single(d => d.Date == MON);
        rejectedDay.Issue.Should().Be(DayIssues.MISSING);
        rejectedDay.Justification!.Status.Should().Be("rejected");
        rejectedDay.Justification.ReviewNote.Should().Be("Sem atestado");

        var second = await _sut.CreateForSelfAsync(COMPANY, MARIA_USER, Info(MON, "dayOff"));

        second.Status.Should().Be("pending");
        second.JustificationId.Should().NotBe(first.JustificationId);
        (await IssuesAsync(MARIA)).Single(d => d.Date == MON).Justification!.JustificationId.Should().Be(second.JustificationId,
            "a ativa tem precedência sobre a recusada");
    }

    [Fact]
    public async Task CreateForSelfAsync_ShouldThrowConflict_WhenRequestAlreadyPending()
    {
        await _sut.CreateForSelfAsync(COMPANY, MARIA_USER, Info(MON));

        var act = () => _sut.CreateForSelfAsync(COMPANY, MARIA_USER, Info(MON));

        await act.Should().ThrowAsync<ConflictException>();
    }

    // ---------- US3: análise ----------

    [Fact]
    public async Task ApproveAsync_ShouldApproveAndTakeDayOutOfPanel_WhenManagerOfTeam()
    {
        var created = await _sut.CreateForSelfAsync(COMPANY, MARIA_USER, Info(MON));
        var entry = await PanelEntryAsync(JOAO_USER, MARIA, MON);
        entry!.Situation.Should().Be("pending");
        entry.Justification!.JustificationId.Should().Be(created.JustificationId);

        var approved = await _sut.ApproveAsync(COMPANY, JOAO_USER, created.JustificationId, new ReviewInsertInfo { Note = "Ok" });

        approved.Status.Should().Be("approved");
        approved.ReviewedBy.Should().BeEquivalentTo(new MemberRef { MemberId = JOAO, Name = "João Lima" });
        approved.ReviewedAt.Should().Be(NOW);
        approved.ReviewNote.Should().Be("Ok");
        (await PanelEntryAsync(JOAO_USER, MARIA, MON)).Should().BeNull();
    }

    [Fact]
    public async Task RejectAsync_ShouldBringMissingBack_WhenOwnerRejects()
    {
        var created = await _sut.CreateForSelfAsync(COMPANY, PEDRO_USER, Info(MON));

        var rejected = await _sut.RejectAsync(COMPANY, ANA_USER, created.JustificationId, null);

        rejected.Status.Should().Be("rejected");
        var entry = await PanelEntryAsync(ANA_USER, PEDRO, MON);
        entry!.Situation.Should().Be("missing");
        entry.Justification.Should().BeNull();
    }

    [Fact]
    public async Task ApproveAsync_ShouldThrowConflict_WhenAlreadyDecided()
    {
        var created = await _sut.CreateForSelfAsync(COMPANY, MARIA_USER, Info(MON));
        await _sut.ApproveAsync(COMPANY, ANA_USER, created.JustificationId, null);

        var approveAgain = () => _sut.ApproveAsync(COMPANY, JOAO_USER, created.JustificationId, null);
        var reject = () => _sut.RejectAsync(COMPANY, ANA_USER, created.JustificationId, null);

        await approveAgain.Should().ThrowAsync<ConflictException>();
        await reject.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task ApproveAsync_ShouldThrowConflict_WhenConcurrentDecisionWins()
    {
        var created = await _sut.CreateForSelfAsync(COMPANY, MARIA_USER, Info(MON));
        _justifications.FailNextUpdate = true;

        var act = () => _sut.ApproveAsync(COMPANY, ANA_USER, created.JustificationId, null);

        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task ApproveAsync_ShouldThrowForbidden_WhenManagerOfAnotherTeam()
    {
        var created = await _sut.CreateForSelfAsync(COMPANY, PEDRO_USER, Info(MON));

        var act = () => _sut.ApproveAsync(COMPANY, JOAO_USER, created.JustificationId, null);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task ApproveAsync_ShouldThrowForbidden_WhenManagerReviewsOwnRequest()
    {
        var created = await _sut.CreateForSelfAsync(COMPANY, JOAO_USER, Info(MON));

        var act = () => _sut.ApproveAsync(COMPANY, JOAO_USER, created.JustificationId, null);

        await act.Should().ThrowAsync<ForbiddenException>().WithMessage(DayJustificationService.OWN_JUSTIFICATION_MESSAGE);
        (await _sut.ApproveAsync(COMPANY, ANA_USER, created.JustificationId, null)).Status.Should().Be("approved");
    }

    [Fact]
    public async Task RejectAsync_ShouldThrowForbidden_WhenCollaborator()
    {
        var created = await _sut.CreateForSelfAsync(COMPANY, PEDRO_USER, Info(MON));

        var act = () => _sut.RejectAsync(COMPANY, MARIA_USER, created.JustificationId, null);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task RejectAsync_ShouldThrowValidation_WhenNoteIsTooLong()
    {
        var created = await _sut.CreateForSelfAsync(COMPANY, PEDRO_USER, Info(MON));

        var act = () => _sut.RejectAsync(COMPANY, ANA_USER, created.JustificationId, new ReviewInsertInfo { Note = new string('x', 501) });

        await act.Should().ThrowAsync<ValidationException>();
    }

    // ---------- 013: justificativa parcial ----------

    [Fact]
    public async Task CreateForMemberAsync_ShouldReturnRangeAndReduceExpected_WhenOwnerJustifiesPartOfDay()
    {
        var result = await _sut.CreateForMemberAsync(COMPANY, ANA_USER, PEDRO, Partial(MON, "13:00", "17:00"));

        result.Status.Should().Be("approved");
        result.StartTime.Should().Be(new TimeOnly(13, 0));
        result.EndTime.Should().Be(new TimeOnly(17, 0));
        result.PartialMinutes.Should().Be(240);
        _justifications.Items.Single().IsPartial.Should().BeTrue();

        var monday = await DayAsync(PEDRO, MON);
        monday.ExpectedMinutes.Should().Be(240);
        monday.Issue.Should().Be(DayIssues.MISSING, "a parcial não tira o dia de sem marcação");
        monday.Justification!.PartialMinutes.Should().Be(240);
    }

    [Fact]
    public async Task CreateForMemberAsync_ShouldBeWholeDay_WhenRangeIsOmitted()
    {
        var result = await _sut.CreateForMemberAsync(COMPANY, ANA_USER, PEDRO, Info(MON));

        result.StartTime.Should().BeNull();
        result.EndTime.Should().BeNull();
        result.PartialMinutes.Should().BeNull();
        (await DayAsync(PEDRO, MON)).ExpectedMinutes.Should().Be(0);
    }

    [Theory]
    [InlineData("08:00", null, "endTime")]
    [InlineData(null, "12:00", "startTime")]
    [InlineData("12:00", "12:00", "endTime")]
    [InlineData("12:00", "08:00", "endTime")]
    public async Task CreateForMemberAsync_ShouldThrowValidation_WhenRangeIsInvalid(string? start, string? end, string field)
    {
        var act = () => _sut.CreateForMemberAsync(COMPANY, ANA_USER, PEDRO, Partial(MON, start, end));

        (await act.Should().ThrowAsync<ValidationException>()).Which.Errors.Should().Contain(e => e.Field == field);
        _justifications.Items.Should().BeEmpty();
    }

    [Theory]
    [InlineData("08:00", null, "endTime")]
    [InlineData(null, "12:00", "startTime")]
    [InlineData("12:00", "11:59", "endTime")]
    public void Create_ShouldThrowValidation_WhenEntityRangeIsInvalid(string? start, string? end, string field)
    {
        var act = () => DayJustification.Create(COMPANY, PEDRO, MON, JustificationType.Medical, null, ANA, true, NOW,
            start is null ? null : TimeOnly.Parse(start), end is null ? null : TimeOnly.Parse(end));

        act.Should().Throw<ValidationException>().Which.Errors.Should().ContainSingle(e => e.Field == field);
    }

    [Fact]
    public async Task CreateForSelfAsync_ShouldBePendingAndNotReduceExpected_WhenCollaboratorRequestsPartOfDay()
    {
        var result = await _sut.CreateForSelfAsync(COMPANY, MARIA_USER, Partial(MON, "08:00", "10:00"));

        result.Status.Should().Be("pending");
        result.PartialMinutes.Should().Be(120);
        var monday = await DayAsync(MARIA, MON);
        monday.ExpectedMinutes.Should().Be(480, "aguardando ainda não abona");
        monday.HasPending.Should().BeTrue();
    }

    [Fact]
    public async Task ApproveAsync_ShouldReduceExpectedByRange_WhenPartialRequestIsApproved()
    {
        var created = await _sut.CreateForSelfAsync(COMPANY, MARIA_USER, Partial(MON, "08:00", "10:00"));

        var approved = await _sut.ApproveAsync(COMPANY, JOAO_USER, created.JustificationId, null);

        approved.Status.Should().Be("approved");
        approved.StartTime.Should().Be(new TimeOnly(8, 0));
        (await DayAsync(MARIA, MON)).ExpectedMinutes.Should().Be(360);
    }

    [Fact]
    public async Task RejectAsync_ShouldNotReduceExpected_WhenPartialRequestIsRejected()
    {
        var created = await _sut.CreateForSelfAsync(COMPANY, MARIA_USER, Partial(MON, "08:00", "10:00"));

        await _sut.RejectAsync(COMPANY, JOAO_USER, created.JustificationId, new ReviewInsertInfo { Note = "Sem comprovante" });

        var monday = await DayAsync(MARIA, MON);
        monday.ExpectedMinutes.Should().Be(480);
        monday.Issue.Should().Be(DayIssues.MISSING);
        monday.Justification!.Status.Should().Be("rejected");
        monday.Justification.PartialMinutes.Should().Be(120);
    }
}
