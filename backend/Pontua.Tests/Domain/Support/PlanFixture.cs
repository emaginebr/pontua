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
using Pontua.DTO.Billing;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Tests.Domain.Support;

/// <summary>
/// Uma empresa com assinatura em memória para os testes do <see cref="SubscriptionService"/> e do
/// <see cref="PlanLimitGuard"/>: repositório de assinatura com contagens configuráveis, transação simulada (a trava exige
/// transação aberta), relógio ajustável e gateway de pagamento que aprova ou recusa.
/// <para>
/// 005: cobranças, dados de cobrança e avisos em memória (com o índice único da tentativa pendente e do id do evento) e a
/// porta de pagamento configurável: <see cref="Mode"/> (<c>simulated</c> confirma/recusa na hora; <c>sandbox</c> deixa
/// pendente), <see cref="CreateStatus"/>, <see cref="RemoteStatus"/> e falhas.
/// </para>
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
        UnitOfWork.Setup(u => u.CommitAsync()).Returns(async () =>
        {
            if (InTransaction) Commits++;
            InTransaction = false;
            // 005: ações pós-commit (chamadas ao provedor), como o UnitOfWork real.
            var actions = _afterCommit.ToList();
            _afterCommit.Clear();
            foreach (var action in actions)
            {
                try { await action(); }
                catch (Exception) { AfterCommitFailures++; }
            }
        });
        UnitOfWork.Setup(u => u.RollbackAsync()).Returns(() =>
        {
            if (InTransaction) Rollbacks++;
            InTransaction = false;
            _afterCommit.Clear();
            return Task.CompletedTask;
        });
        UnitOfWork.Setup(u => u.AfterCommit(It.IsAny<Func<Task>>())).Callback((Func<Task> action) => _afterCommit.Add(action));

        Repository.Setup(r => r.GetForUpdateAsync(COMPANY)).ReturnsAsync(() =>
        {
            if (!InTransaction)
                throw new InvalidOperationException("A assinatura só pode ser travada dentro de uma transação (R-04).");
            Locks++;
            return Subscription;
        });
        Repository.Setup(r => r.GetAsync(COMPANY)).ReturnsAsync(() => Subscription);
        Repository.Setup(r => r.GetByProviderSubscriptionIdAsync(It.IsAny<string>()))
            .ReturnsAsync((string id) => Subscription.ProviderSubscriptionId == id ? Subscription : null);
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

        SetupGateway();
        SetupBilling();

        Companies.Setup(r => r.GetByIdAsync(COMPANY))
            .ReturnsAsync(new Company { CompanyId = COMPANY, Name = "Padaria Sol", OwnerUserId = OWNER_USER, TimeZone = TIME_ZONE });
        Users.Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync(new List<User> { new() { UserId = OWNER_USER, Name = "Ana Silva" } });
        // 007: responsável atual (destinatário dos emails de plano).
        Users.Setup(r => r.GetByIdAsync(It.IsAny<long>())).ReturnsAsync((long id) => id == OWNER_USER
            ? new User { UserId = OWNER_USER, Name = OwnerName, Email = OWNER_EMAIL }
            : null);
        Outbox.Setup(o => o.EnqueueAsync(It.IsAny<EmailType>(), It.IsAny<string>(), It.IsAny<string?>(),
                It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<string?>(), It.IsAny<long?>(), It.IsAny<long?>()))
            .ReturnsAsync((EmailType type, string to, string? _, IReadOnlyDictionary<string, string> values, string? dedupe,
                long? _, long? _) =>
            {
                if (dedupe != null && Enqueued.Any(e => e.DedupeKey == dedupe))
                    return false;
                Enqueued.Add(new EnqueuedEmail(type, to, values, dedupe, InTransaction));
                return true;
            });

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
            Billing.Object,
            new PlanChangeInsertInfoValidator(),
            Outbox.Object,
            NullLogger<SubscriptionService>.Instance);

        Guard = new PlanLimitGuard(Service, Repository.Object, InvitationRepository.Object, UnitOfWork.Object, Clock.Object);
        Events = new PaymentEventService(Service, Repository.Object, Billing.Object, UnitOfWork.Object, Gateway.Object, Clock.Object,
            NullLogger<PaymentEventService>.Instance);
        BillingService = new BillingService(Billing.Object, Companies.Object, Access.Object, Service, Events, Gateway.Object,
            UnitOfWork.Object, new CompanyClock(Clock.Object), Clock.Object, new BillingProfileInsertInfoValidator(),
            NullLogger<BillingService>.Instance);
    }

    private void SetupGateway()
    {
        Gateway.SetupGet(g => g.Mode).Returns(() => Mode);
        Gateway.Setup(g => g.CreateSubscriptionAsync(It.IsAny<GatewaySubscriptionRequest>())).ReturnsAsync((GatewaySubscriptionRequest request) =>
        {
            if (CreateFails)
                throw new PaymentGatewayFailureException(PaymentGatewayFailureKind.Unavailable, "Asaas indisponível.");
            Charges.Add(request);
            var subscriptionId = $"sub_{Charges.Count}";
            return new GatewaySubscriptionResult
            {
                ProviderSubscriptionId = subscriptionId,
                FirstPayment = NewGatewayPayment(request, subscriptionId)
            };
        });
        Gateway.Setup(g => g.ChargeRenewalAsync(It.IsAny<GatewaySubscriptionRequest>())).ReturnsAsync((GatewaySubscriptionRequest request) =>
        {
            Charges.Add(request);
            return NewGatewayPayment(request, null);
        });
        Gateway.Setup(g => g.EnsureCustomerAsync(It.IsAny<GatewayCustomerRequest>())).ReturnsAsync((GatewayCustomerRequest request) =>
        {
            if (CustomerFailure != null)
                throw CustomerFailure;
            CustomerRequests.Add(request);
            return request.ExistingCustomerId ?? $"cus_{CustomerRequests.Count}";
        });
        Gateway.Setup(g => g.CancelSubscriptionAsync(It.IsAny<string>())).Returns((string id) =>
        {
            CanceledSubscriptions.Add(id);
            return Task.CompletedTask;
        });
        Gateway.Setup(g => g.UpdateSubscriptionAsync(It.IsAny<string>(), It.IsAny<GatewaySubscriptionUpdate>()))
            .Returns((string id, GatewaySubscriptionUpdate update) =>
            {
                if (UpdateFails)
                    throw new PaymentGatewayFailureException(PaymentGatewayFailureKind.Unavailable, "Asaas indisponível.");
                SubscriptionUpdates.Add((id, update));
                return Task.CompletedTask;
            });
        Gateway.Setup(g => g.CancelPaymentAsync(It.IsAny<string>())).Returns((string id) =>
        {
            CanceledPayments.Add(id);
            return Task.CompletedTask;
        });
        Gateway.Setup(g => g.ListSubscriptionPaymentsAsync(It.IsAny<string>())).ReturnsAsync((string _) =>
        {
            SubscriptionPaymentQueries++;
            return SubscriptionPayments.ToList();
        });
        Gateway.Setup(g => g.RefundPaymentAsync(It.IsAny<string>())).Returns((string id) =>
        {
            Refunds.Add(id);
            return Task.CompletedTask;
        });
        Gateway.Setup(g => g.GetPaymentAsync(It.IsAny<string>())).ReturnsAsync((string id) =>
        {
            RemoteQueries++;
            if (RemoteFails)
                throw new PaymentGatewayFailureException(PaymentGatewayFailureKind.Unavailable, "Asaas indisponível.");
            return RemoteStatus == null ? null : new GatewayPaymentInfo { ProviderPaymentId = id, Status = RemoteStatus };
        });
        Gateway.Setup(g => g.GetPaymentInstructionsAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync((string _, string method) => new GatewayPaymentInstructions
            {
                Pix = method == "pix" ? new GatewayPixInstructions { Payload = "00020126-pix", QrCodeImage = "data:image/png;base64,AAA" } : null,
                Boleto = method == "boleto" ? new GatewayBoletoInstructions { IdentificationField = "23793.38128", BankSlipUrl = "https://boleto.pdf" } : null
            });
    }

    private GatewayPaymentInfo NewGatewayPayment(GatewaySubscriptionRequest request, string? subscriptionId)
    {
        var simulated = Mode == GatewayCodes.MODE_SIMULATED;
        var status = Declines
            ? GatewayCodes.STATUS_DECLINED
            : CreateStatus ?? (simulated ? GatewayCodes.STATUS_CONFIRMED : GatewayCodes.STATUS_PENDING);
        return new GatewayPaymentInfo
        {
            ProviderPaymentId = simulated ? $"sim-{Charges.Count}" : $"pay_{Charges.Count}",
            ProviderSubscriptionId = subscriptionId,
            Status = status,
            Method = request.Method,
            AmountCents = request.AmountCents,
            DueDate = request.NextDueDate,
            InvoiceUrl = simulated ? null : $"https://sandbox.asaas.com/i/{Charges.Count}"
        };
    }

    private void SetupBilling()
    {
        Billing.Setup(r => r.GetProfileAsync(COMPANY)).ReturnsAsync(() => Profile);
        Billing.Setup(r => r.HasProfileAsync(COMPANY)).ReturnsAsync(() => Profile != null);
        Billing.Setup(r => r.InsertProfileAsync(It.IsAny<CompanyBillingProfile>())).ReturnsAsync((CompanyBillingProfile p) =>
        {
            p.CompanyBillingProfileId = 1;
            Profile = p;
            return p;
        });
        Billing.Setup(r => r.UpdateProfileAsync(It.IsAny<CompanyBillingProfile>())).ReturnsAsync((CompanyBillingProfile p) =>
        {
            ProfileUpdates++;
            return p;
        });
        Billing.Setup(r => r.GetPaymentAsync(It.IsAny<long>())).ReturnsAsync((long id) => Payments.FirstOrDefault(p => p.PaymentId == id));
        Billing.Setup(r => r.GetPaymentByProviderIdAsync(It.IsAny<string>()))
            .ReturnsAsync((string id) => Payments.FirstOrDefault(p => p.ProviderPaymentId == id));
        Billing.Setup(r => r.ListPendingChangeAttemptsAsync(COMPANY)).ReturnsAsync(() =>
            Payments.Where(p => p.IsChangeAttempt && p.Status == PaymentStatus.Pending).ToList());
        Billing.Setup(r => r.ListOpenRenewalsAsync(COMPANY)).ReturnsAsync(() =>
            Payments.Where(p => p.Kind == PaymentKind.Renewal && p.IsOpen).ToList());
        Billing.Setup(r => r.GetOpenRenewalAsync(COMPANY)).ReturnsAsync(() =>
            Payments.Where(p => p.Kind == PaymentKind.Renewal && p.IsOpen).OrderByDescending(p => p.PaymentId).FirstOrDefault());
        Billing.Setup(r => r.GetConfirmedRenewalStartingAtAsync(COMPANY, It.IsAny<DateTime>())).ReturnsAsync((long _, DateTime start) =>
            Payments.Where(p => p.Kind == PaymentKind.Renewal && p.Status == PaymentStatus.Confirmed && p.PeriodStart == start)
                .OrderByDescending(p => p.PaymentId).FirstOrDefault());
        Billing.Setup(r => r.ListPaymentsAsync(COMPANY, It.IsAny<int>())).ReturnsAsync((long _, int take) =>
            Payments.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.PaymentId).Take(take).ToList());
        Billing.Setup(r => r.GetOpenPaymentAsync(COMPANY)).ReturnsAsync(() =>
            Payments.Where(p => p.IsOpen).OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.PaymentId).FirstOrDefault());
        Billing.Setup(r => r.GetOpenChangeAttemptAsync(COMPANY)).ReturnsAsync(() =>
            Payments.Where(p => p.IsChangeAttempt && p.IsOpen)
                .OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.PaymentId).FirstOrDefault());
        Billing.Setup(r => r.ListOpenPaymentsAsync(COMPANY)).ReturnsAsync(() =>
            Payments.Where(p => p.IsOpen && p.ProviderPaymentId != null).ToList());
        Billing.Setup(r => r.InsertPaymentAsync(It.IsAny<Payment>())).ReturnsAsync((Payment p) =>
        {
            if (FailPaymentInsert)
                throw new InvalidOperationException("Falha simulada ao gravar a cobrança.");
            // Índice único parcial ix_payments_company_pending_change (FR-007).
            if (p.IsChangeAttempt && p.Status == PaymentStatus.Pending
                && Payments.Any(o => o.CompanyId == p.CompanyId && o.IsChangeAttempt && o.Status == PaymentStatus.Pending))
                throw new UniqueConstraintViolationException("ix_payments_company_pending_change");
            p.PaymentId = Payments.Count + 1;
            Payments.Add(p);
            return p;
        });
        Billing.Setup(r => r.UpdatePaymentAsync(It.IsAny<Payment>())).ReturnsAsync((Payment p) => p);
        Billing.Setup(r => r.TryInsertEventAsync(It.IsAny<PaymentWebhookEvent>())).ReturnsAsync((PaymentWebhookEvent e) =>
        {
            if (WebhookEvents.Any(o => o.ProviderEventId == e.ProviderEventId))
                return false;
            e.PaymentWebhookEventId = WebhookEvents.Count + 1;
            WebhookEvents.Add(e);
            return true;
        });
        Billing.Setup(r => r.UpdateEventAsync(It.IsAny<PaymentWebhookEvent>())).Returns(Task.CompletedTask);
    }

    /// <summary>Adiciona uma cobrança à empresa (padrão: tentativa de contratação pendente do Equipe mensal no PIX).</summary>
    public Payment AddPayment(
        PaymentKind kind = PaymentKind.Contract,
        PaymentStatus status = PaymentStatus.Pending,
        PlanCode plan = PlanCode.Team,
        BillingPeriod period = BillingPeriod.Monthly,
        PaymentMethod method = PaymentMethod.Pix,
        DateTime? lastSyncedAt = null)
    {
        var id = Payments.Count + 1;
        var payment = new Payment
        {
            PaymentId = id,
            CompanyId = COMPANY,
            Kind = kind,
            Plan = plan,
            BillingPeriod = period,
            AmountCents = PlanCatalog.PriceCents(plan, period),
            Method = method,
            Status = status,
            DueDate = DateOnly.FromDateTime(Now),
            ProviderPaymentId = $"pay_old{id}",
            ProviderSubscriptionId = $"sub_old{id}",
            InvoiceUrl = $"https://sandbox.asaas.com/i/old{id}",
            LastSyncedAt = lastSyncedAt,
            CreatedByUserId = OWNER_USER,
            CreatedAt = Now,
            UpdatedAt = Now
        };
        Payments.Add(payment);
        return payment;
    }

    /// <summary>Dados de cobrança da empresa (CNPJ válido), opcionalmente já ligados a um cliente no provedor.</summary>
    public CompanyBillingProfile WithProfile(string? customerId = null)
    {
        Profile = new CompanyBillingProfile
        {
            CompanyBillingProfileId = 1,
            CompanyId = COMPANY,
            Name = "Padaria Sol Ltda",
            CpfCnpj = VALID_CNPJ,
            Email = "financeiro@padaria.com",
            AsaasCustomerId = customerId,
            CreatedAt = Now,
            UpdatedAt = Now
        };
        return Profile;
    }

    /// <summary>Usa o provedor real (porta mockada) em vez do simulado.</summary>
    public PlanFixture WithProvider()
    {
        Mode = GatewayCodes.MODE_SANDBOX;
        return this;
    }

    public const string VALID_CNPJ = "12345678000195";
    public const string OWNER_EMAIL = "ana.silva@padaria.com";

    /// <summary>Nome do responsável atual (os emails de plano usam o primeiro nome).</summary>
    public string OwnerName { get; set; } = "Ana Silva";

    /// <summary>Email enfileirado no outbox (007), com a indicação de que havia transação aberta no momento.</summary>
    public sealed record EnqueuedEmail(EmailType Type, string To, IReadOnlyDictionary<string, string> Values, string? DedupeKey,
        bool InTransaction);

    public Mock<IEmailOutbox> Outbox { get; } = new();
    public List<EnqueuedEmail> Enqueued { get; } = new();
    public const string VALID_CPF = "52998224725";

    public Mock<ISubscriptionRepository<CompanySubscription, PlanChange>> Repository { get; } = new();
    public Mock<IInvitationRepository<Invitation>> InvitationRepository { get; } = new();
    public Mock<ICompanyRepository<Company>> Companies { get; } = new();
    public Mock<IUserRepository<User>> Users { get; } = new();
    public Mock<IUnitOfWork> UnitOfWork { get; } = new();
    public Mock<ICompanyAccessPolicy> Access { get; } = new();
    public Mock<IClock> Clock { get; } = new();
    public Mock<IPaymentGatewayAppService> Gateway { get; } = new();
    public Mock<IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent>> Billing { get; } = new();

    public SubscriptionService Service { get; }
    public PlanLimitGuard Guard { get; }
    public PaymentEventService Events { get; }
    public BillingService BillingService { get; }

    // ---------- 005: porta de pagamento e cobranças ----------

    /// <summary><c>simulated</c> (padrão, fluxo da 004) ou <c>sandbox</c> (provedor real).</summary>
    public string Mode { get; set; } = GatewayCodes.MODE_SIMULATED;

    /// <summary>Situação da 1ª cobrança criada; nulo = confirmada no simulado, pendente no provedor real.</summary>
    public string? CreateStatus { get; set; }

    /// <summary>Situação devolvida por <c>GetPaymentAsync</c> no provedor; nulo = cobrança inexistente.</summary>
    public string? RemoteStatus { get; set; } = GatewayCodes.STATUS_PENDING;

    public bool CreateFails { get; set; }
    public bool RemoteFails { get; set; }
    public bool FailPaymentInsert { get; set; }
    public PaymentGatewayFailureException? CustomerFailure { get; set; }
    public int RemoteQueries { get; private set; }
    public int ProfileUpdates { get; private set; }
    public CompanyBillingProfile? Profile { get; set; }
    public List<Payment> Payments { get; } = new();
    public List<PaymentWebhookEvent> WebhookEvents { get; } = new();
    public List<GatewayCustomerRequest> CustomerRequests { get; } = new();
    public List<string> CanceledSubscriptions { get; } = new();
    public List<string> Refunds { get; } = new();
    public List<string> CanceledPayments { get; } = new();
    public List<(string SubscriptionId, GatewaySubscriptionUpdate Update)> SubscriptionUpdates { get; } = new();

    /// <summary>Cobranças da assinatura no provedor (sincronização de renovações sem webhook).</summary>
    public List<GatewayPaymentInfo> SubscriptionPayments { get; } = new();
    public int SubscriptionPaymentQueries { get; private set; }
    public bool UpdateFails { get; set; }
    public int AfterCommitFailures { get; private set; }
    private readonly List<Func<Task>> _afterCommit = new();

    public DateTime Now { get; set; }
    public CompanySubscription Subscription { get; private set; }
    public List<PlanChange> Changes { get; } = new();
    public List<GatewaySubscriptionRequest> Charges { get; } = new();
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
