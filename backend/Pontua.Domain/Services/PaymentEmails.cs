using System.Globalization;
using Microsoft.Extensions.Logging;
using Pontua.Domain.Enums;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>
/// Avisos de cobrança (008, R-06; ver <see cref="IPaymentEmails"/>). Valores dos templates: <c>companyName</c>,
/// <c>planName</c>, <c>amount</c>, <c>dueDate</c>, <c>methodLabel</c>, <c>validUntil</c> e <c>firstName</c> (só para o
/// responsável; o e-mail de cobrança é da empresa e recebe a saudação sem nome). Dedupe
/// <c>payment-{tipo}:{paymentId}:{owner|billing}</c>. Falha ao enfileirar não desfaz a regra de negócio.
/// </summary>
public class PaymentEmails : IPaymentEmails
{
    public const string ROLE_OWNER = "owner";
    public const string ROLE_BILLING = "billing";

    private static readonly CultureInfo PT_BR = CultureInfo.GetCultureInfo("pt-BR");

    private readonly IEmailOutbox _outbox;
    private readonly ICompanyRepository<Company> _companyRepository;
    private readonly IUserRepository<User> _userRepository;
    private readonly IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent, CompanySavedCard, PaymentReconciliationRun> _billingRepository;
    private readonly ICompanyClock _companyClock;
    private readonly ILogger<PaymentEmails> _logger;

    public PaymentEmails(
        IEmailOutbox outbox,
        ICompanyRepository<Company> companyRepository,
        IUserRepository<User> userRepository,
        IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent, CompanySavedCard, PaymentReconciliationRun> billingRepository,
        ICompanyClock companyClock,
        ILogger<PaymentEmails> logger)
    {
        _outbox = outbox;
        _companyRepository = companyRepository;
        _userRepository = userRepository;
        _billingRepository = billingRepository;
        _companyClock = companyClock;
        _logger = logger;
    }

    public Task RenewalCreatedAsync(Payment payment) =>
        payment.Method == PaymentMethod.CreditCard ? Task.CompletedTask : SendAsync(EmailType.PaymentCreated, payment);

    public Task RenewalConfirmedAsync(Payment payment) => SendAsync(EmailType.PaymentConfirmed, payment);

    public Task RenewalOverdueAsync(Payment payment) => SendAsync(EmailType.PaymentOverdue, payment);

    public Task RenewalRefusedAsync(Payment payment) => SendAsync(EmailType.PaymentRefused, payment);

    /// <summary>Destinatários (responsável e e-mail de cobrança, sem repetir) e valores comuns.</summary>
    private async Task SendAsync(EmailType type, Payment payment)
    {
        var company = await _companyRepository.GetByIdAsync(payment.CompanyId);
        if (company == null)
            return;

        var owner = await _userRepository.GetByIdAsync(company.OwnerUserId);
        var profile = await _billingRepository.GetProfileAsync(payment.CompanyId);
        var values = Values(type, payment, company);

        var sent = 0;
        if (owner != null && !string.IsNullOrWhiteSpace(owner.Email))
        {
            var ownerValues = new Dictionary<string, string>(values) { ["firstName"] = EmailValues.FirstName(owner.Name) };
            await _outbox.EnqueueAsync(type, owner.Email, owner.Name, ownerValues, DedupeKey(type, payment, ROLE_OWNER),
                payment.CompanyId, owner.UserId);
            sent++;
        }

        var billingEmail = profile?.Email?.Trim();
        if (!string.IsNullOrEmpty(billingEmail)
            && !string.Equals(User.NormalizeEmail(billingEmail), User.NormalizeEmail(owner?.Email ?? string.Empty), StringComparison.Ordinal))
        {
            await _outbox.EnqueueAsync(type, billingEmail, profile!.Name, values, DedupeKey(type, payment, ROLE_BILLING),
                payment.CompanyId);
            sent++;
        }

        if (sent == 0)
            _logger.LogWarning("Aviso {Type} da cobrança {PaymentId} não enfileirado: empresa {CompanyId} sem destinatário.",
                type, payment.PaymentId, payment.CompanyId);
    }

    private Dictionary<string, string> Values(EmailType type, Payment payment, Company company)
    {
        var values = new Dictionary<string, string>
        {
            ["companyName"] = company.Name,
            ["planName"] = EmailValues.PlanName(payment.Plan, payment.BillingPeriod),
            ["amount"] = EmailValues.Amount(payment.AmountCents, null)
        };

        switch (type)
        {
            case EmailType.PaymentCreated:
                values["dueDate"] = payment.DueDate.ToString("dd/MM/yyyy", PT_BR);
                values["methodLabel"] = payment.Method == PaymentMethod.Boleto ? "boleto" : "PIX";
                break;
            case EmailType.PaymentOverdue:
                values["dueDate"] = payment.DueDate.ToString("dd/MM/yyyy", PT_BR);
                break;
            case EmailType.PaymentConfirmed:
                // Vigência paga (renovação paga antes do fim: a que começa no vencimento).
                if (payment.PeriodEnd != null)
                    values["validUntil"] = EmailValues.Date(_companyClock, payment.PeriodEnd.Value, company.TimeZone);
                break;
        }

        return values;
    }

    public static string DedupeKey(EmailType type, Payment payment, string role) =>
        $"{type.TemplateName()}:{payment.PaymentId}:{role}";
}
