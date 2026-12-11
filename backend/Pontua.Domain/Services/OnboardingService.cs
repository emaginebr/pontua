using Microsoft.Extensions.Logging;
using Pontua.Domain.Exceptions;
using Pontua.Domain.Interfaces;
using Pontua.Domain.Models;
using Pontua.DTO.Auth;
using Pontua.Infra.Interfaces.Repository;

namespace Pontua.Domain.Services;

/// <summary>
/// Assistente de cadastro (007, R-08; data-model.md › users). O passo é derivado, nunca gravado:
/// <list type="number">
/// <item><c>verify</c>: validação exigida e pendente (vale mesmo fora do assistente, ex.: cadastro por convite com outro email);</item>
/// <item><c>done</c>: <c>onboarding_completed_at</c> preenchido (contas anteriores à 007 vêm preenchidas pela migration);</item>
/// <item><c>company</c>: sem <c>onboarding_company_id</c>;</item>
/// <item><c>payment</c>: a empresa do assistente tem cobrança de contratação/troca em aberto;</item>
/// <item><c>plan</c>: empresa criada, plano ainda não concluído (<c>POST onboarding/complete</c> encerra).</item>
/// </list>
/// </summary>
public class OnboardingService : IOnboardingService
{
    private readonly IUserRepository<User> _userRepository;
    private readonly IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent, CompanySavedCard, PaymentReconciliationRun> _billingRepository;
    private readonly IClock _clock;
    private readonly ILogger<OnboardingService> _logger;

    public OnboardingService(
        IUserRepository<User> userRepository,
        IBillingRepository<CompanyBillingProfile, Payment, PaymentWebhookEvent, CompanySavedCard, PaymentReconciliationRun> billingRepository,
        IClock clock,
        ILogger<OnboardingService> logger)
    {
        _userRepository = userRepository;
        _billingRepository = billingRepository;
        _clock = clock;
        _logger = logger;
    }

    public async Task<OnboardingInfo> GetAsync(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        var info = new OnboardingInfo
        {
            Pending = user.OnboardingCompletedAt == null,
            CompanyId = user.OnboardingCompanyId
        };

        if (user.IsEmailVerificationPending)
            info.Step = OnboardingSteps.VERIFY;
        else if (!info.Pending)
            info.Step = OnboardingSteps.DONE;
        else if (user.OnboardingCompanyId is not { } companyId)
            info.Step = OnboardingSteps.COMPANY;
        else
            info.Step = await _billingRepository.GetOpenChangeAttemptAsync(companyId) != null
                ? OnboardingSteps.PAYMENT
                : OnboardingSteps.PLAN;
        return info;
    }

    public async Task CompleteAsync(long userId)
    {
        var user = await _userRepository.GetByIdAsync(userId) ?? throw new UnauthorizedException();
        if (user.IsEmailVerificationPending)
            throw new EmailNotVerifiedException();
        if (user.OnboardingCompletedAt != null)
            return; // idempotente

        var now = _clock.UtcNow;
        user.OnboardingCompletedAt = now;
        user.UpdatedAt = now;
        await _userRepository.UpdateAsync(user);
        _logger.LogInformation("Assistente de cadastro concluído: usuário {UserId}.", userId);
    }
}
