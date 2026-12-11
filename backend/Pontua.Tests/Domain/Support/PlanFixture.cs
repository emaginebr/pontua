using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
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
using Pontua.DTO.Settings;
using Pontua.Infra.Interfaces.AppServices;
using Pontua.Infra.Interfaces.Repository;

using Pontua.Tests.Support;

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
/// <para>
/// 008: <c>applied_at</c> atômico (<c>TryMarkAppliedAsync</c>), valor relido no provedor (padrão: o da cobrança local;
/// <see cref="RemoteAmountCents"/> força outro), cartão (<see cref="CardOutcome"/>), IP do comprador e PDF do boleto.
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

    /// <summary>Chave AES-256 fixa dos testes do cartão salvo (32 bytes).</summary>
    public static readonly byte[] ENCRYPTION_KEY = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();

    /// <param name="savedCardEnabled">
    /// Com <c>true</c>, liga o cartão salvo (R-10) com <see cref="ENCRYPTION_KEY"/>; padrão desligado (sem
    /// <c>Security:SecretEncryptionKey</c>).
    /// </param>
    public PlanFixture(bool savedCardEnabled = false)
    {
        Now = START;
        Protector = savedCardEnabled ? new Pontua.Infra.AppServices.AesGcmSecretProtector(ENCRYPTION_KEY) : null;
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
            _eventsAtBegin = WebhookEvents.Count;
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
            // Avisos gravados na transação desfeita somem (como no banco).
            if (InTransaction && WebhookEvents.Count > _eventsAtBegin)
                WebhookEvents.RemoveRange(_eventsAtBegin, WebhookEvents.Count - _eventsAtBegin);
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
        ClientIp.Setup(c => c.GetRemoteIp()).Returns(CLIENT_IP);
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

        SavedCards = new SavedCardService(Billing.Object, Gateway.Object, Access.Object, Companies.Object,
            new CompanyClock(Clock.Object), Clock.Object, SavedCardLogger, Protector);
        PaymentEmails = new PaymentEmails(Outbox.Object, Companies.Object, Users.Object, Billing.Object,
            new CompanyClock(Clock.Object), NullLogger<PaymentEmails>.Instance);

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
            new PaymentInsertInfoValidator(Clock.Object),
            ClientIp.Object,
            () => Events!,
            Options.Create(Settings),
            SavedCards,
            PaymentEmails,
            ServiceLogger);

        Guard = new PlanLimitGuard(Service, Repository.Object, InvitationRepository.Object, UnitOfWork.Object, Clock.Object);
        Events = new PaymentEventService(Service, Repository.Object, Billing.Object, UnitOfWork.Object, Gateway.Object, Clock.Object,
            Options.Create(Settings), SavedCards, PaymentEmails, EventsLogger);
        BillingService = new BillingService(Billing.Object, Companies.Object, Access.Object, Service, Events, Gateway.Object,
            UnitOfWork.Object, new CompanyClock(Clock.Object), Clock.Object, new BillingProfileInsertInfoValidator(),
            new PaymentInsertInfoValidator(Clock.Object), ClientIp.Object, Options.Create(Settings), SavedCards, BillingLogger);
    }

    private void SetupGateway()
    {
        Gateway.SetupGet(g => g.Mode).Returns(() => Mode);
        Gateway.Setup(g => g.CreateSubscriptionAsync(It.IsAny<GatewaySubscriptionRequest>())).ReturnsAsync((GatewaySubscriptionRequest request) =>
        {
            if (CreateFails)
                throw CreateFailure ?? new PaymentGatewayFailureException(PaymentGatewayFailureKind.Unavailable, "Provedor indisponível.");
            Charges.Add(request);
            if (request.Card != null)
                return NewCardSubscription(request);
            var subscriptionId = $"sub_{Charges.Count}";
            return new GatewaySubscriptionResult
            {
                ProviderSubscriptionId = subscriptionId,
                FirstPayment = NewGatewayPayment(request, subscriptionId)
            };
        });
        Gateway.Setup(g => g.PayWithCardAsync(It.IsAny<string>(), It.IsAny<GatewayCardPayment>()))
            .ReturnsAsync((string id, GatewayCardPayment card) =>
            {
                CardPayments.Add((id, card));
                if (CardOutcome == GatewayCardOutcome.Approved)
                    RemoteStatusById[id] = GatewayCodes.STATUS_CONFIRMED;
                return new GatewayCardResult { Outcome = CardOutcome, CardBrand = "VISA", CardLast4 = "4242" };
            });
        Gateway.Setup(g => g.UpdateSubscriptionCardAsync(It.IsAny<string>(), It.IsAny<GatewayCardPayment>()))
            .ReturnsAsync((string id, GatewayCardPayment card) =>
            {
                CardUpdates.Add((id, card));
                return new GatewayCardResult { Outcome = CardOutcome, CardBrand = "VISA", CardLast4 = "4242" };
            });
        Gateway.Setup(g => g.GetBankSlipPdfAsync(It.IsAny<string>())).ReturnsAsync((string _) => BankSlipPdf);
        Gateway.Setup(g => g.TokenizeCardAsync(It.IsAny<GatewayTokenizeRequest>())).ReturnsAsync((GatewayTokenizeRequest request) =>
        {
            if (TokenizeFails)
                throw new PaymentGatewayFailureException(PaymentGatewayFailureKind.Unavailable, "Tokenização indisponível.");
            Tokenizations.Add(request);
            // Mesma bandeira/final que o provedor mockado devolve nas cobranças com cartão.
            return new GatewayCardToken { Token = $"{TOKEN_PREFIX}{Tokenizations.Count}", CardBrand = "VISA", CardLast4 = "4242" };
        });
        Gateway.Setup(g => g.DisableCustomerNotificationsAsync(It.IsAny<string>())).Returns((string id) =>
        {
            if (DisableNotificationsFails)
                throw new PaymentGatewayFailureException(PaymentGatewayFailureKind.Unavailable, "Provedor indisponível.");
            NotificationsDisabled.Add(id);
            return Task.CompletedTask;
        });
        Gateway.Setup(g => g.GetSubscriptionAsync(It.IsAny<string>())).ReturnsAsync((string _) => RemoteSubscription);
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
                    throw new PaymentGatewayFailureException(PaymentGatewayFailureKind.Unavailable, "Provedor indisponível.");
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
                throw new PaymentGatewayFailureException(PaymentGatewayFailureKind.Unavailable, "Provedor indisponível.");
            var status = RemoteStatusById.TryGetValue(id, out var byId) ? byId : RemoteStatus;
            if (status == null)
                return null;
            var local = Payments.FirstOrDefault(p => p.ProviderPaymentId == id);
            return new GatewayPaymentInfo
            {
                ProviderPaymentId = id,
                ProviderSubscriptionId = local?.ProviderSubscriptionId,
                Status = status,
                AmountCents = RemoteAmountCents ?? local?.AmountCents ?? 0
            };
        });
        Gateway.Setup(g => g.GetPaymentInstructionsAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync((string _, string method) => new GatewayPaymentInstructions
            {
                Pix = method == "pix" ? new GatewayPixInstructions { Payload = "00020126-pix", QrCodeImage = "data:image/png;base64,AAA" } : null,
                Boleto = method == "boleto" ? new GatewayBoletoInstructions { IdentificationField = "23793.38128" } : null
            });
    }

    /// <summary>Assinatura com cartão (R-01): aprovado captura na hora; recusado/rejeitado não cria a assinatura.</summary>
    private GatewaySubscriptionResult NewCardSubscription(GatewaySubscriptionRequest request)
    {
        if (CardOutcome is GatewayCardOutcome.Refused or GatewayCardOutcome.Invalid)
            return new GatewaySubscriptionResult { Outcome = CardOutcome, FirstPayment = new GatewayPaymentInfo { Status = GatewayCodes.STATUS_PENDING } };

        var subscriptionId = $"sub_{Charges.Count}";
        var paymentId = $"pay_{Charges.Count}";
        var status = CardOutcome == GatewayCardOutcome.Approved ? GatewayCodes.STATUS_CONFIRMED : GatewayCodes.STATUS_PENDING;
        RemoteStatusById[paymentId] = status;
        return new GatewaySubscriptionResult
        {
            ProviderSubscriptionId = subscriptionId,
            Outcome = CardOutcome,
            FirstPayment = new GatewayPaymentInfo
            {
                ProviderPaymentId = paymentId,
                ProviderSubscriptionId = subscriptionId,
                Status = status,
                Method = request.Method,
                AmountCents = request.AmountCents,
                DueDate = request.NextDueDate,
                CardBrand = "VISA",
                CardLast4 = "4242"
            }
        };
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
            DueDate = request.NextDueDate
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
        // 008 (R-04): UPDATE … WHERE applied_at IS NULL.
        Billing.Setup(r => r.TryMarkAppliedAsync(It.IsAny<long>(), It.IsAny<DateTime>())).ReturnsAsync((long id, DateTime at) =>
        {
            MarkAppliedCalls++;
            var payment = Payments.FirstOrDefault(p => p.PaymentId == id);
            if (payment == null || payment.AppliedAt != null)
                return false;
            payment.AppliedAt = at;
            payment.Status = PaymentStatus.Confirmed;
            payment.ConfirmedAt ??= at;
            return true;
        });
        Billing.Setup(r => r.TryInsertEventAsync(It.IsAny<PaymentWebhookEvent>())).ReturnsAsync((PaymentWebhookEvent e) =>
        {
            if (WebhookEvents.Any(o => o.ProviderEventId == e.ProviderEventId))
                return false;
            e.PaymentWebhookEventId = WebhookEvents.Count + 1;
            WebhookEvents.Add(e);
            return true;
        });
        Billing.Setup(r => r.UpdateEventAsync(It.IsAny<PaymentWebhookEvent>())).Returns(Task.CompletedTask);

        // 008 (R-03): cobrança confirmada que abriu a vigência (base do crédito proporcional).
        Billing.Setup(r => r.GetConfirmedPaymentOpeningPeriodAsync(COMPANY, It.IsAny<DateTime>())).ReturnsAsync((long _, DateTime start) =>
            Payments.Where(p => p.Status == PaymentStatus.Confirmed && p.PeriodStart == start)
                .OrderByDescending(p => p.PaymentId).FirstOrDefault());
        // 008 (R-06): clientes com as notificações do provedor ainda ligadas.
        Billing.Setup(r => r.ListCompanyIdsWithProviderNotificationsPendingAsync(It.IsAny<int>())).ReturnsAsync((int _) =>
            Profile is { ProviderCustomerId: not null, ProviderNotificationsDisabledAt: null } ? new List<long> { COMPANY } : new List<long>());
        // 008 (R-10): cartão salvo (um por empresa).
        Billing.Setup(r => r.GetSavedCardAsync(COMPANY)).ReturnsAsync(() => SavedCard);
        Billing.Setup(r => r.UpsertSavedCardAsync(It.IsAny<CompanySavedCard>())).ReturnsAsync((CompanySavedCard card) =>
        {
            if (SaveCardFails)
                throw new InvalidOperationException("Falha ao gravar o cartão.");
            if (SavedCard != null)
                card.CreatedAt = SavedCard.CreatedAt;
            card.CompanySavedCardId = 1;
            SavedCard = card;
            return card;
        });
        Billing.Setup(r => r.DeleteSavedCardAsync(COMPANY)).ReturnsAsync(() =>
        {
            var had = SavedCard != null;
            SavedCard = null;
            return had;
        });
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
            ProviderCustomerId = customerId,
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

    /// <summary>
    /// Pagamento desligado (R-07): <c>Mode = disabled</c> e toda chamada à porta lança
    /// <see cref="PaymentGatewayFailureException"/> (como o <c>DisabledPaymentGatewayAppService</c>); as chamadas ficam
    /// em <see cref="DisabledGatewayCalls"/>.
    /// </summary>
    public PlanFixture WithDisabledPayments()
    {
        Mode = GatewayCodes.MODE_DISABLED;
        var real = new Pontua.Infra.AppServices.DisabledPaymentGatewayAppService();
        Gateway.Setup(g => g.CreateSubscriptionAsync(It.IsAny<GatewaySubscriptionRequest>()))
            .Returns((GatewaySubscriptionRequest r) => Disabled("CreateSubscription", () => real.CreateSubscriptionAsync(r)));
        Gateway.Setup(g => g.PayWithCardAsync(It.IsAny<string>(), It.IsAny<GatewayCardPayment>()))
            .Returns((string id, GatewayCardPayment c) => Disabled("PayWithCard", () => real.PayWithCardAsync(id, c)));
        Gateway.Setup(g => g.UpdateSubscriptionCardAsync(It.IsAny<string>(), It.IsAny<GatewayCardPayment>()))
            .Returns((string id, GatewayCardPayment c) => Disabled("UpdateSubscriptionCard", () => real.UpdateSubscriptionCardAsync(id, c)));
        Gateway.Setup(g => g.UpdateSubscriptionAsync(It.IsAny<string>(), It.IsAny<GatewaySubscriptionUpdate>()))
            .Returns((string id, GatewaySubscriptionUpdate u) => Disabled("UpdateSubscription", () => real.UpdateSubscriptionAsync(id, u)));
        Gateway.Setup(g => g.CancelSubscriptionAsync(It.IsAny<string>()))
            .Returns((string id) => Disabled("CancelSubscription", () => real.CancelSubscriptionAsync(id)));
        Gateway.Setup(g => g.CancelPaymentAsync(It.IsAny<string>()))
            .Returns((string id) => Disabled("CancelPayment", () => real.CancelPaymentAsync(id)));
        Gateway.Setup(g => g.EnsureCustomerAsync(It.IsAny<GatewayCustomerRequest>()))
            .Returns((GatewayCustomerRequest r) => Disabled("EnsureCustomer", () => real.EnsureCustomerAsync(r)));
        Gateway.Setup(g => g.GetPaymentAsync(It.IsAny<string>()))
            .Returns((string id) => Disabled("GetPayment", () => real.GetPaymentAsync(id)));
        Gateway.Setup(g => g.GetSubscriptionAsync(It.IsAny<string>()))
            .Returns((string id) => Disabled("GetSubscription", () => real.GetSubscriptionAsync(id)));
        Gateway.Setup(g => g.ListSubscriptionPaymentsAsync(It.IsAny<string>()))
            .Returns((string id) => Disabled("ListSubscriptionPayments", () => real.ListSubscriptionPaymentsAsync(id)));
        Gateway.Setup(g => g.TokenizeCardAsync(It.IsAny<GatewayTokenizeRequest>()))
            .Returns((GatewayTokenizeRequest r) => Disabled("TokenizeCard", () => real.TokenizeCardAsync(r)));
        Gateway.Setup(g => g.DisableCustomerNotificationsAsync(It.IsAny<string>()))
            .Returns((string id) => Disabled("DisableCustomerNotifications", () => real.DisableCustomerNotificationsAsync(id)));
        Gateway.Setup(g => g.RefundPaymentAsync(It.IsAny<string>()))
            .Returns((string id) => Disabled("RefundPayment", () => real.RefundPaymentAsync(id)));
        Gateway.Setup(g => g.GetPaymentInstructionsAsync(It.IsAny<string>(), It.IsAny<string>()))
            .Returns((string id, string method) => Disabled("GetPaymentInstructions", () => real.GetPaymentInstructionsAsync(id, method)));
        Gateway.Setup(g => g.GetBankSlipPdfAsync(It.IsAny<string>()))
            .Returns((string id) => Disabled("GetBankSlipPdf", () => real.GetBankSlipPdfAsync(id)));
        return this;
    }

    /// <summary>Chamadas à porta com o pagamento desligado (R-07): o fluxo deve evitá-las.</summary>
    public List<string> DisabledGatewayCalls { get; } = new();

    private Task Disabled(string name, Func<Task> call)
    {
        DisabledGatewayCalls.Add(name);
        return call();
    }

    private Task<T> Disabled<T>(string name, Func<Task<T>> call)
    {
        DisabledGatewayCalls.Add(name);
        return call();
    }

    // ---------- 008: cartão salvo (R-10), avisos (R-06) e logs ----------

    public const string TOKEN_PREFIX = "tok_test_";
    public ISecretProtector? Protector { get; }
    public SavedCardService SavedCards { get; }
    public PaymentEmails PaymentEmails { get; }
    public CompanySavedCard? SavedCard { get; set; }
    public bool SaveCardFails { get; set; }
    public bool TokenizeFails { get; set; }
    public bool DisableNotificationsFails { get; set; }
    public List<GatewayTokenizeRequest> Tokenizations { get; } = new();
    public List<string> NotificationsDisabled { get; } = new();
    public ListLogger<SubscriptionService> ServiceLogger { get; } = new();
    public ListLogger<PaymentEventService> EventsLogger { get; } = new();
    public ListLogger<BillingService> BillingLogger { get; } = new();
    public ListLogger<SavedCardService> SavedCardLogger { get; } = new();

    /// <summary>Todas as mensagens de log dos serviços de pagamento (para as varreduras de vazamento).</summary>
    public IEnumerable<string> AllLogMessages =>
        ServiceLogger.Messages.Concat(EventsLogger.Messages).Concat(BillingLogger.Messages).Concat(SavedCardLogger.Messages);

    /// <summary>Grava um cartão salvo cifrado para <paramref name="customerId"/> (exige o recurso ligado).</summary>
    public CompanySavedCard WithSavedCard(string customerId = "cus_1", string token = "tok_saved", string last4 = "4242",
        long? sourcePaymentId = null)
    {
        SavedCard = new CompanySavedCard
        {
            CompanySavedCardId = 1,
            CompanyId = COMPANY,
            ProviderCustomerId = customerId,
            TokenEncrypted = (Protector ?? throw new InvalidOperationException("Cartão salvo desligado na fixture.")).Protect(token),
            Brand = "VISA",
            Last4 = last4,
            SavedByUserId = OWNER_USER,
            SourcePaymentId = sourcePaymentId,
            CreatedAt = Now,
            UpdatedAt = Now
        };
        return SavedCard;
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
    public Mock<IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent, CompanySavedCard, PaymentReconciliationRun>> Billing { get; } = new();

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
    public PaymentGatewayFailureException? CreateFailure { get; set; }

    // ---------- 008 ----------
    public PaymentsSettings Settings { get; } = new();
    public Mock<IClientIpAccessor> ClientIp { get; } = new();
    public const string CLIENT_IP = "203.0.113.7";

    /// <summary>Resultado do cartão na criação da assinatura, no pagamento da cobrança e na troca do cartão.</summary>
    public GatewayCardOutcome CardOutcome { get; set; } = GatewayCardOutcome.Approved;

    /// <summary>Situação no provedor por id de cobrança (prevalece sobre <see cref="RemoteStatus"/>).</summary>
    public Dictionary<string, string?> RemoteStatusById { get; } = new();

    /// <summary>Valor relido no provedor; nulo = o valor da cobrança local.</summary>
    public int? RemoteAmountCents { get; set; }

    public GatewaySubscriptionInfo? RemoteSubscription { get; set; }
    public byte[]? BankSlipPdf { get; set; } = { 0x25, 0x50, 0x44, 0x46 };
    public List<(string PaymentId, GatewayCardPayment Card)> CardPayments { get; } = new();
    public List<(string SubscriptionId, GatewayCardPayment Card)> CardUpdates { get; } = new();
    public int MarkAppliedCalls { get; private set; }
    private int _eventsAtBegin;

    /// <summary>A cobrança passou a <paramref name="status"/> no provedor e o ponto único foi chamado (aviso/polling).</summary>
    public Task<PaymentEventOutcome> ApplyRemoteAsync(string providerPaymentId, string status)
    {
        RemoteStatusById[providerPaymentId] = status;
        return Events.ApplyAsync(providerPaymentId);
    }

    /// <summary>Bloco de cartão digitado válido (titular vazio → dados de cobrança da empresa).</summary>
    public static PaymentInsertInfo Card(string number = "4111111111111111") => new()
    {
        Method = PaymentInsertInfo.METHOD_CREDIT_CARD,
        CreditCard = new CreditCardInfo { HolderName = "ANA SILVA", Number = number, ExpiryMonth = "12", ExpiryYear = "2035", Ccv = "123" },
        CreditCardHolder = new CreditCardHolderInfo { PostalCode = "01310100", AddressNumber = "100", Phone = "11987654321" }
    };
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
