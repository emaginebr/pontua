using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Domain.Services;
using Pontua.Domain.Validators;
using Pontua.DTO.Payments;
using Pontua.DTO.Plans;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Tests.Domain.Support;

/// <summary>
/// Uma empresa com assinatura em memória para os testes do <see cref="SubscriptionService"/> e do
/// <see cref="PlanLimitGuard"/>: repositório de assinatura com contagens configuráveis, transação simulada (a trava exige
/// transação aberta), relógio ajustável e gateway de pagamento que aprova ou recusa.
/// </summary>
internal sealed class PlanFixture
{
    public const long COMPANY = 3;
    public const long OWNER_USER = 7;
    public const long EMPLOYEE_USER = 9;
    public const string TIME_ZONE = "America/Sao_Paulo";

    /// <summary>2026-12-02 15:00 UTC = 12:00 em São Paulo.</summary>
    public static readonly DateTime START = new(2026, 12, 2, 15, 0, 0, DateTimeKind.Utc);

    public PlanFixture()
    {
        Now = START;
        Subscription = new CompanySubscription
        {
            CompanySubscriptionId = 1,
            CompanyId = COMPANY,
            CreatedAt = START,
            UpdatedAt = START
        };
        Subscription.StartPeriod(PlanCode.Free, null, START);

        Clock.Setup(c => c.UtcNow).Returns(() => Now);

        UnitOfWork.SetupGet(u => u.HasActiveTransaction).Returns(() => InTransaction);
        UnitOfWork.Setup(u => u.BeginTransactionAsync()).Returns(() =>
        {
            if (InTransaction)
                throw new InvalidOperationException("Já existe uma transação aberta.");
            InTransaction = true;
            return Task.CompletedTask;
        });
        UnitOfWork.Setup(u => u.CommitAsync()).Returns(() =>
        {
            if (InTransaction) Commits++;
            InTransaction = false;
            return Task.CompletedTask;
        });
        UnitOfWork.Setup(u => u.RollbackAsync()).Returns(() =>
        {
            if (InTransaction) Rollbacks++;
            InTransaction = false;
            return Task.CompletedTask;
        });

        Repository.Setup(r => r.GetForUpdateAsync(COMPANY)).ReturnsAsync(() =>
        {
            if (!InTransaction)
                throw new InvalidOperationException("A assinatura só pode ser travada dentro de uma transação (R-04).");
            Locks++;
            return Subscription;
        });
        Repository.Setup(r => r.GetAsync(COMPANY)).ReturnsAsync(() => Subscription);
        Repository.Setup(r => r.InsertAsync(It.IsAny<CompanySubscription>())).ReturnsAsync((CompanySubscription s) =>
        {
            Subscription = s;
            return s;
        });
        Repository.Setup(r => r.UpdateAsync(It.IsAny<CompanySubscription>())).ReturnsAsync((CompanySubscription s) => s);
        Repository.Setup(r => r.InsertChangeAsync(It.IsAny<PlanChange>())).ReturnsAsync((PlanChange c) =>
        {
            c.PlanChangeId = Changes.Count + 1;
            Changes.Add(c);
            return c;
        });
        Repository.Setup(r => r.ListChangesAsync(COMPANY, It.IsAny<int>())).ReturnsAsync((long _, int take) =>
            Changes.OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.PlanChangeId).Take(take).ToList());
        Repository.Setup(r => r.CountActiveMembersAsync(COMPANY)).ReturnsAsync(() => Members);
        Repository.Setup(r => r.CountActiveTeamsAsync(COMPANY)).ReturnsAsync(() => Teams);
        Repository.Setup(r => r.CountActivePositionsAsync(COMPANY)).ReturnsAsync(() => Positions);
        Repository.Setup(r => r.SumReservedSeatsAsync(COMPANY, It.IsAny<DateTime>(), It.IsAny<long?>()))
            .ReturnsAsync((long _, DateTime utcNow, long? exclude) => Invitations
                .Where(i => i.RevokedAt == null && i.ExpiresAt > utcNow && !i.IsExhausted && i.InvitationId != exclude)
                .Sum(i => i.RemainingUses));

        InvitationRepository.Setup(r => r.GetAcceptedCountAsync(It.IsAny<long>()))
            .ReturnsAsync((long id) => Invitations.Single(i => i.InvitationId == id).AcceptedCount);

        Gateway.SetupGet(g => g.Mode).Returns(PlanCodes.PAYMENT_MODE_SIMULATED);
        Gateway.Setup(g => g.ChargeAsync(It.IsAny<PaymentRequest>())).ReturnsAsync((PaymentRequest request) =>
        {
            Charges.Add(request);
            return new PaymentResponse { Approved = !Declines, Reference = $"sim-{Charges.Count}" };
        });

        Companies.Setup(r => r.GetByIdAsync(COMPANY))
            .ReturnsAsync(new Company { CompanyId = COMPANY, Name = "Padaria Sol", OwnerUserId = OWNER_USER, TimeZone = TIME_ZONE });
        Users.Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync(new List<User> { new() { UserId = OWNER_USER, Name = "Ana Silva" } });

        var owner = new AccessContext { CompanyId = COMPANY, UserId = OWNER_USER, MemberId = 12, IsActive = true, IsOwner = true };
        var employee = new AccessContext { CompanyId = COMPANY, UserId = EMPLOYEE_USER, MemberId = 14, IsActive = true };
        Access.Setup(a => a.RequireMemberAsync(COMPANY, OWNER_USER)).ReturnsAsync(owner);
        Access.Setup(a => a.RequireMemberAsync(COMPANY, EMPLOYEE_USER)).ReturnsAsync(employee);
        Access.Setup(a => a.RequireOwnerAsync(COMPANY, OWNER_USER)).ReturnsAsync(owner);
        Access.Setup(a => a.RequireOwnerAsync(COMPANY, EMPLOYEE_USER))
            .ThrowsAsync(new ForbiddenException("Somente o responsável pela empresa pode realizar esta operação."));

        Service = new SubscriptionService(
            Repository.Object,
            Companies.Object,
            Users.Object,
            UnitOfWork.Object,
            Access.Object,
            new CompanyClock(Clock.Object),
            Clock.Object,
            Gateway.Object,
            new PlanChangeInsertInfoValidator(),
            NullLogger<SubscriptionService>.Instance);

        Guard = new PlanLimitGuard(Service, Repository.Object, InvitationRepository.Object, UnitOfWork.Object, Clock.Object);
    }

    public Mock<ISubscriptionRepository<CompanySubscription, PlanChange>> Repository { get; } = new();
    public Mock<IInvitationRepository<Invitation>> InvitationRepository { get; } = new();
    public Mock<ICompanyRepository<Company>> Companies { get; } = new();
    public Mock<IUserRepository<User>> Users { get; } = new();
    public Mock<IUnitOfWork> UnitOfWork { get; } = new();
    public Mock<ICompanyAccessPolicy> Access { get; } = new();
    public Mock<IClock> Clock { get; } = new();
    public Mock<IPaymentGatewayAppService> Gateway { get; } = new();

    public SubscriptionService Service { get; }
    public PlanLimitGuard Guard { get; }

    public DateTime Now { get; set; }
    public CompanySubscription Subscription { get; private set; }
    public List<PlanChange> Changes { get; } = new();
    public List<PaymentRequest> Charges { get; } = new();
    public List<Invitation> Invitations { get; } = new();
    public int Members { get; set; } = 1;
    public int Teams { get; set; }

    /// <summary>Cargos não arquivados (a empresa nasce com o cargo do responsável).</summary>
    public int Positions { get; set; } = 1;
    public bool Declines { get; set; }
    public bool InTransaction { get; private set; }
    public int Commits { get; private set; }
    public int Rollbacks { get; private set; }
    public int Locks { get; private set; }

    /// <summary>Coloca a empresa no plano a partir de <paramref name="start"/> (padrão: agora).</summary>
    public PlanFixture OnPlan(PlanCode plan, BillingPeriod? period = null, DateTime? start = null)
    {
        Subscription.StartPeriod(plan, period, start ?? Now);
        return this;
    }

    /// <summary>Agenda uma troca para baixo direto na assinatura.</summary>
    public PlanFixture Scheduled(PlanCode plan, BillingPeriod? period = null)
    {
        Subscription.ScheduledPlan = plan;
        Subscription.ScheduledBillingPeriod = plan == PlanCode.Free ? null : period;
        Subscription.ScheduledByUserId = OWNER_USER;
        Subscription.ScheduledAt = Now;
        return this;
    }

    /// <summary>Convite ativo com <paramref name="maxUses"/> vagas, das quais <paramref name="accepted"/> já usadas.</summary>
    public Invitation AddInvitation(int maxUses, int accepted = 0, DateTime? revokedAt = null, DateTime? expiresAt = null)
    {
        var invitation = new Invitation
        {
            InvitationId = Invitations.Count + 1,
            CompanyId = COMPANY,
            MaxUses = maxUses,
            AcceptedCount = accepted,
            RevokedAt = revokedAt,
            ExpiresAt = expiresAt ?? Now.AddDays(7),
            CreatedAt = Now
        };
        Invitations.Add(invitation);
        return invitation;
    }

    /// <summary>Roda <paramref name="action"/> numa transação simulada (como o serviço chamador do guard).</summary>
    public async Task InTransactionAsync(Func<Task> action)
    {
        await UnitOfWork.Object.BeginTransactionAsync();
        try
        {
            await action();
            await UnitOfWork.Object.CommitAsync();
        }
        catch
        {
            await UnitOfWork.Object.RollbackAsync();
            throw;
        }
    }

    public static PlanChangeInsertInfo Change(string plan, string? period = null) => new() { Plan = plan, BillingPeriod = period };
}
