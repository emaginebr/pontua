using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Pontua.Application;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.DTO.Companies;
using Pontua.DTO.Invitations;
using Pontua.DTO.Plans;
using Pontua.DTO.Positions;
using Pontua.DTO.Schedules;
using Pontua.Infra.Context;

namespace Pontua.Tests.Integration;

/// <summary>
/// Limites do plano contra PostgreSQL real (<c>PONTUA_TEST_DB</c>): a trava <c>FOR UPDATE</c> na linha de
/// <c>company_subscriptions</c> (R-04) garante que aceites simultâneos pela última vaga não ultrapassam o limite (SC-001).
/// O EF InMemory não trava linhas, por isso este teste só roda com o banco.
/// </summary>
[Trait("Category", "Integration")]
public sealed class PlanLimitConcurrencyTests : IAsyncLifetime
{
    private ServiceProvider? _provider;

    public async Task InitializeAsync()
    {
        var connectionString = IntegrationFactAttribute.ConnectionString;
        if (string.IsNullOrWhiteSpace(connectionString))
            return; // testes marcados como ignorados pelo IntegrationFactAttribute

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"ConnectionStrings:{Startup.CONNECTION_STRING_NAME}"] = connectionString,
                ["Jwt:Secret"] = "integration-tests-only-secret-with-at-least-32-bytes",
                ["Jwt:Issuer"] = "pontua",
                ["Jwt:Audience"] = "pontua",
                ["App:FrontendBaseUrl"] = "http://localhost:5173",
                ["Payment:SimulatedResult"] = "approve"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.ConfigurePontua(configuration, new TestHostEnvironment());
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PontuaContext>().Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (_provider != null)
            await _provider.DisposeAsync();
    }

    [IntegrationFact]
    public async Task AcceptAsync_ShouldLetOnlyOneIn_When10UsersAcceptConcurrentlyForTheLastSeat()
    {
        // Grátis (10 colaboradores): responsável + convite de 9 vagas; depois 8 membros entram por fora do convite,
        // então resta exatamente 1 vaga para quem aceitar o convite.
        var (companyId, ownerUserId) = await CreateCompanyAsync();
        var token = await CreateInvitationAsync(companyId, ownerUserId, maxUses: 9);
        await AddMembersAsync(companyId, 8);
        var guests = await AddUsersAsync(10);

        var outcomes = await Task.WhenAll(guests.Select(userId => Task.Run(async () =>
        {
            using var scope = _provider!.CreateScope();
            try
            {
                await scope.ServiceProvider.GetRequiredService<IInvitationService>().AcceptAsync(token, userId);
                return "ok";
            }
            catch (PlanLimitException ex)
            {
                return ex.Code;
            }
        })));

        outcomes.Count(o => o == "ok").Should().Be(1);
        outcomes.Count(o => o == PlanLimitException.PLAN_LIMIT_MEMBERS).Should().Be(9);

        using var check = _provider!.CreateScope();
        var context = check.ServiceProvider.GetRequiredService<PontuaContext>();
        (await context.Members.CountAsync(m => m.CompanyId == companyId && m.Status == MemberStatus.Active)).Should().Be(10);
        (await context.Invitations.Where(i => i.Token == token).Select(i => i.AcceptedCount).SingleAsync()).Should().Be(1);
    }

    [IntegrationFact]
    public async Task CreateAsync_ShouldStartCompanyOnFree_AndRefuseTeamsWithPlanCode()
    {
        var (companyId, ownerUserId) = await CreateCompanyAsync();

        using var scope = _provider!.CreateScope();
        var company = await scope.ServiceProvider.GetRequiredService<ICompanyService>().GetAsync(companyId, ownerUserId);
        company.Plan!.Code.Should().Be(PlanCodes.FREE);
        company.Plan.Usage.Members.Should().Be(1);

        var context = scope.ServiceProvider.GetRequiredService<PontuaContext>();
        (await context.CompanySubscriptions.CountAsync(s => s.CompanyId == companyId)).Should().Be(1);
        (await context.PlanChanges.CountAsync(c => c.CompanyId == companyId && c.Kind == PlanChangeKind.Initial)).Should().Be(1);

        var act = () => scope.ServiceProvider.GetRequiredService<ITeamService>()
            .CreateAsync(companyId, ownerUserId, new Pontua.DTO.Teams.TeamInsertInfo { Name = "Suporte" });
        (await act.Should().ThrowAsync<PlanLimitException>()).Which.Code.Should().Be(PlanLimitException.PLAN_LIMIT_TEAMS);
    }

    [IntegrationFact]
    public async Task ChangeAsync_ShouldUpgradeThenAllowTeams()
    {
        var (companyId, ownerUserId) = await CreateCompanyAsync();

        using (var scope = _provider!.CreateScope())
        {
            var result = await scope.ServiceProvider.GetRequiredService<ISubscriptionService>()
                .ChangeAsync(companyId, ownerUserId, new PlanChangeInsertInfo { Plan = "team", BillingPeriod = "yearly" });
            result.Result.Should().Be(PlanCodes.RESULT_APPLIED);
            result.Overview!.Limits.MaxTeams.Should().Be(5);
        }

        using (var scope = _provider!.CreateScope())
        {
            var team = await scope.ServiceProvider.GetRequiredService<ITeamService>()
                .CreateAsync(companyId, ownerUserId, new Pontua.DTO.Teams.TeamInsertInfo { Name = "Suporte" });
            team.Name.Should().Be("Suporte");
        }
    }

    // ---------------------------------------------------------------- Cargos (adendo, R-11 a R-13)

    [IntegrationFact]
    public async Task CreatePositionAsync_ShouldLetOnlyTwoIn_When6CreateConcurrentlyOnFree()
    {
        // Grátis (3 cargos) e a empresa nasce com o cargo do responsável: cabem só mais 2.
        var (companyId, ownerUserId) = await CreateCompanyAsync();

        var outcomes = await Task.WhenAll(Enumerable.Range(1, 6).Select(i => Task.Run(async () =>
        {
            using var scope = _provider!.CreateScope();
            try
            {
                await scope.ServiceProvider.GetRequiredService<IPositionService>()
                    .CreateAsync(companyId, ownerUserId, NoPunchPosition($"Cargo {i}"));
                return "ok";
            }
            catch (PlanLimitException ex)
            {
                return ex.Code;
            }
        })));

        outcomes.Count(o => o == "ok").Should().Be(2);
        outcomes.Count(o => o == PlanLimitException.PLAN_LIMIT_POSITIONS).Should().Be(4);
        using var check = _provider!.CreateScope();
        var context = check.ServiceProvider.GetRequiredService<PontuaContext>();
        (await context.Positions.CountAsync(p => p.CompanyId == companyId)).Should().Be(3);
    }

    [IntegrationFact]
    public async Task Positions_ShouldArchiveOutOfTheLimit_RefuseUnarchiveWhenFull_AndDeleteUnusedWithInvitations()
    {
        var (companyId, ownerUserId) = await CreateCompanyAsync();
        long extraId, unusedId;
        using (var scope = _provider!.CreateScope())
        {
            var positions = scope.ServiceProvider.GetRequiredService<IPositionService>();
            extraId = (await positions.CreateAsync(companyId, ownerUserId, NoPunchPosition("Extra"))).PositionId;
            unusedId = (await positions.CreateAsync(companyId, ownerUserId, NoPunchPosition("Sem uso"))).PositionId;

            var fourth = () => positions.CreateAsync(companyId, ownerUserId, NoPunchPosition("Quarto"));
            var refused = (await fourth.Should().ThrowAsync<PlanLimitException>()).Which;
            refused.Code.Should().Be(PlanLimitException.PLAN_LIMIT_POSITIONS);
            refused.Message.Should().Be("Seu plano permite até 3 cargos.");
        }

        // Convite pendente no cargo sem uso + ex-membro no cargo "Extra".
        using (var scope = _provider!.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IInvitationService>()
                .CreateAsync(companyId, ownerUserId, new InvitationInsertInfo { PositionId = unusedId, MaxUses = 2 });
            await scope.ServiceProvider.GetRequiredService<IInvitationService>()
                .CreateAsync(companyId, ownerUserId, new InvitationInsertInfo { PositionId = extraId });
        }
        await AddFormerMemberAsync(companyId, extraId);

        // Excluir cargo com ex-membro → 409; arquivar → sai do limite e revoga o convite ativo.
        using (var scope = _provider!.CreateScope())
        {
            var positions = scope.ServiceProvider.GetRequiredService<IPositionService>();
            var delete = () => positions.DeleteAsync(companyId, ownerUserId, extraId);
            (await delete.Should().ThrowAsync<ConflictException>()).Which.Message
                .Should().Be("Este cargo já teve colaboradores e não pode ser excluído. Arquive-o para tirá-lo do limite.");

            await positions.ArchiveAsync(companyId, ownerUserId, extraId);
            await positions.ArchiveAsync(companyId, ownerUserId, extraId); // idempotente

            var company = await scope.ServiceProvider.GetRequiredService<ICompanyService>().GetAsync(companyId, ownerUserId);
            company.Plan!.Usage.Positions.Should().Be(2);
            company.Plan.Limits.MaxPositions.Should().Be(3);

            (await positions.ListAsync(companyId, ownerUserId)).Select(p => p.PositionId).Should().NotContain(extraId);
            var archived = (await positions.ListAsync(companyId, ownerUserId, "archived")).Should().ContainSingle().Which;
            archived.PositionId.Should().Be(extraId);
            archived.ArchivedAt.Should().NotBeNull();
            archived.HasMemberHistory.Should().BeTrue();
            (await positions.ListAsync(companyId, ownerUserId)).Single(p => p.PositionId == unusedId)
                .HasMemberHistory.Should().BeFalse("convite pendente não é histórico de membro");
        }

        using (var scope = _provider!.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<PontuaContext>();
            (await context.Invitations.Where(i => i.PositionId == extraId).Select(i => i.RevokedAt).SingleAsync())
                .Should().NotBeNull("arquivar revoga os convites ativos do cargo");

            // Cargo arquivado é somente leitura.
            var invite = () => scope.ServiceProvider.GetRequiredService<IInvitationService>()
                .CreateAsync(companyId, ownerUserId, new InvitationInsertInfo { PositionId = extraId });
            var archivedError = (await invite.Should().ThrowAsync<PositionArchivedException>()).Which;
            archivedError.Message.Should().Be("Este cargo está arquivado.");
            archivedError.Code.Should().Be(PositionArchivedException.POSITION_ARCHIVED);
        }

        // Com a vaga liberada, cria-se outro cargo; desarquivar no limite é recusado.
        using (var scope = _provider!.CreateScope())
        {
            var positions = scope.ServiceProvider.GetRequiredService<IPositionService>();
            await positions.CreateAsync(companyId, ownerUserId, NoPunchPosition("Novo"));
            var unarchive = () => positions.UnarchiveAsync(companyId, ownerUserId, extraId);
            (await unarchive.Should().ThrowAsync<PlanLimitException>()).Which.Code.Should().Be(PlanLimitException.PLAN_LIMIT_POSITIONS);
        }

        // Cargo que nunca teve colaborador: exclui com convites e jornadas; aí o desarquivar cabe.
        using (var scope = _provider!.CreateScope())
        {
            var positions = scope.ServiceProvider.GetRequiredService<IPositionService>();
            await positions.DeleteAsync(companyId, ownerUserId, unusedId);
            await positions.UnarchiveAsync(companyId, ownerUserId, extraId);
            await positions.UnarchiveAsync(companyId, ownerUserId, extraId); // idempotente
        }

        using (var scope = _provider!.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<PontuaContext>();
            (await context.Positions.AnyAsync(p => p.PositionId == unusedId)).Should().BeFalse();
            (await context.Invitations.AnyAsync(i => i.PositionId == unusedId)).Should().BeFalse();
            (await context.Schedules.AnyAsync(sc => sc.PositionId == unusedId)).Should().BeFalse();
            var extra = await context.Positions.SingleAsync(p => p.PositionId == extraId);
            extra.ArchivedAt.Should().BeNull();
            extra.ArchivedByUserId.Should().BeNull();
        }
    }

    [IntegrationFact]
    public async Task ChangeAsync_ShouldBlockDowngradeWithPositionsToRemove()
    {
        var (companyId, ownerUserId) = await CreateCompanyAsync();
        using (var scope = _provider!.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ISubscriptionService>()
                .ChangeAsync(companyId, ownerUserId, new PlanChangeInsertInfo { Plan = "team", BillingPeriod = "monthly" });
            var positions = scope.ServiceProvider.GetRequiredService<IPositionService>();
            for (var i = 1; i <= 5; i++)
                await positions.CreateAsync(companyId, ownerUserId, NoPunchPosition($"Cargo {i}"));
        }

        using (var scope = _provider!.CreateScope())
        {
            var act = () => scope.ServiceProvider.GetRequiredService<ISubscriptionService>()
                .ChangeAsync(companyId, ownerUserId, new PlanChangeInsertInfo { Plan = "free" });

            var error = (await act.Should().ThrowAsync<PlanLimitException>()).Which;
            error.Code.Should().Be(PlanLimitException.PLAN_DOWNGRADE_BLOCKED);
            error.Gap!.PositionsToRemove.Should().Be(3);
            error.Message.Should().Be("Exclua ou arquive 3 cargos para mudar para o plano Grátis.");
        }
    }

    private static PositionInsertInfo NoPunchPosition(string name) =>
        new() { Name = name, Schedule = new ScheduleInput { RecordsPunches = false } };

    /// <summary>Membro desativado que esteve no cargo (histórico em <c>member_positions</c>), direto no banco.</summary>
    private async Task AddFormerMemberAsync(long companyId, long positionId)
    {
        var userId = (await AddUsersAsync(1)).Single();
        using var scope = _provider!.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PontuaContext>();
        var now = DateTime.UtcNow;
        var member = new Member
        {
            CompanyId = companyId, UserId = userId, Status = MemberStatus.Inactive, JoinedAt = now.AddDays(-40),
            ActiveSince = DateOnly.FromDateTime(now.AddDays(-40)), DeactivatedAt = now.AddDays(-1), CreatedAt = now, UpdatedAt = now
        };
        context.Members.Add(member);
        await context.SaveChangesAsync();
        context.MemberPositions.Add(new MemberPosition
        {
            MemberId = member.MemberId, PositionId = positionId, EffectiveFrom = DateOnly.FromDateTime(now.AddDays(-40)),
            CreatedByUserId = userId, CreatedAt = now
        });
        await context.SaveChangesAsync();
    }

    private async Task<(long CompanyId, long OwnerUserId)> CreateCompanyAsync()
    {
        using var scope = _provider!.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PontuaContext>();
        var owner = NewUser("Responsável");
        context.Users.Add(owner);
        await context.SaveChangesAsync();

        var company = await scope.ServiceProvider.GetRequiredService<ICompanyService>()
            .CreateAsync(owner.UserId, new CompanyInsertInfo { Name = $"Empresa de teste {Guid.NewGuid():N}" });
        return (company.CompanyId, owner.UserId);
    }

    private async Task<string> CreateInvitationAsync(long companyId, long ownerUserId, int maxUses)
    {
        using var scope = _provider!.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PontuaContext>();
        var positionId = await context.Positions.Where(p => p.CompanyId == companyId).Select(p => p.PositionId).FirstAsync();
        var invitation = await scope.ServiceProvider.GetRequiredService<IInvitationService>()
            .CreateAsync(companyId, ownerUserId, new InvitationInsertInfo { PositionId = positionId, MaxUses = maxUses });
        return invitation.Token;
    }

    /// <summary>Adiciona membros ativos direto no banco (sem passar pelo limite) com o cargo do responsável.</summary>
    private async Task AddMembersAsync(long companyId, int count)
    {
        using var scope = _provider!.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PontuaContext>();
        var now = DateTime.UtcNow;
        var ownerPosition = await context.MemberPositions
            .Join(context.Members, mp => mp.MemberId, m => m.MemberId, (mp, m) => new { mp, m })
            .Where(x => x.m.CompanyId == companyId)
            .Select(x => x.mp)
            .FirstAsync();

        var userIds = await AddUsersAsync(count);
        var members = userIds.Select(userId => new Member
        {
            CompanyId = companyId,
            UserId = userId,
            Status = MemberStatus.Active,
            JoinedAt = now,
            ActiveSince = ownerPosition.EffectiveFrom,
            CreatedAt = now,
            UpdatedAt = now
        }).ToList();
        context.Members.AddRange(members);
        await context.SaveChangesAsync();

        context.MemberPositions.AddRange(members.Select(m => new MemberPosition
        {
            MemberId = m.MemberId,
            PositionId = ownerPosition.PositionId,
            EffectiveFrom = ownerPosition.EffectiveFrom,
            CreatedByUserId = ownerPosition.CreatedByUserId,
            CreatedAt = now
        }));
        await context.SaveChangesAsync();
    }

    private async Task<List<long>> AddUsersAsync(int count)
    {
        using var scope = _provider!.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PontuaContext>();
        var users = Enumerable.Range(0, count).Select(i => NewUser($"Pessoa {i + 1}")).ToList();
        context.Users.AddRange(users);
        await context.SaveChangesAsync();
        return users.Select(u => u.UserId).ToList();
    }

    private static User NewUser(string name)
    {
        var now = DateTime.UtcNow;
        return new User
        {
            Name = name,
            Email = $"teste-{Guid.NewGuid():N}@pontua.test",
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "Pontua.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
