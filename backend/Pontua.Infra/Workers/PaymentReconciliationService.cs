using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pontua.Domain.Interfaces;
using Pontua.DTO.Settings;
using Pontua.Infra.Context;

namespace Pontua.Infra.Workers;

/// <summary>
/// Worker da conciliação de pagamentos (008, R-05): 1ª rodada <c>Payments:ReconciliationFirstDelaySeconds</c> (60 s)
/// após subir, depois a cada <c>Payments:ReconciliationIntervalMinutes</c> (10 min). Cada rodada (frequente + diária,
/// que só roda a partir de <c>Payments:DailyRunHourUtc</c> e uma vez por dia) fica dentro de
/// <c>pg_try_advisory_lock</c>: com várias réplicas, uma roda e as outras pulam. Registrado só com
/// provedor real (<c>Payment:Provider</c>). Logs só com o tipo do erro.
/// </summary>
public sealed class PaymentReconciliationService : BackgroundService
{
    /// <summary>Chave da trava consultiva da conciliação (constante do Pontua).</summary>
    public const long ADVISORY_LOCK_KEY = 7_008_005_001;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IPaymentReconciliationRunner _runner;
    private readonly PaymentsSettings _settings;
    private readonly ILogger<PaymentReconciliationService> _logger;

    public PaymentReconciliationService(IServiceScopeFactory scopeFactory, IPaymentReconciliationRunner runner,
        IOptions<PaymentsSettings> settings, ILogger<PaymentReconciliationService> logger)
    {
        _scopeFactory = scopeFactory;
        _runner = runner;
        _settings = settings.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Conciliação de pagamentos ativa (1ª rodada em {Delay}s, depois a cada {Interval} min).",
            _settings.ReconciliationFirstDelaySeconds, _settings.ReconciliationIntervalMinutes);
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(_settings.ReconciliationFirstDelaySeconds), stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(_settings.ReconciliationIntervalMinutes));
            do
            {
                await RunRoundAsync(stoppingToken);
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    /// <summary>Uma rodada dentro da trava entre réplicas; sem a trava, pula. Nunca lança (exceto cancelamento).</summary>
    public async Task<bool> RunRoundAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<PontuaContext>();
            await using var round = await AdvisoryLock.TryAcquireAsync(context, ADVISORY_LOCK_KEY, cancellationToken);
            if (round == null)
            {
                _logger.LogInformation("Conciliação: outra instância está rodando; rodada pulada.");
                return false;
            }

            await _runner.RunFrequentAsync(cancellationToken);
            await _runner.RunDailyAsync(cancellationToken);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Conciliação: rodada falhou ({ExceptionType}); tenta na próxima.", ex.GetType().Name);
            return false;
        }
    }
}

/// <summary>
/// Trava consultiva de sessão do PostgreSQL (<c>pg_try_advisory_lock</c>) mantida numa conexão aberta do contexto até o
/// descarte (<c>pg_advisory_unlock</c>). Banco não relacional (testes em memória) → sempre obtida.
/// </summary>
public sealed class AdvisoryLock : IAsyncDisposable
{
    private readonly PontuaContext? _context;
    private readonly long _key;
    private bool _released;

    private AdvisoryLock(PontuaContext? context, long key)
    {
        _context = context;
        _key = key;
    }

    /// <summary>Tenta obter a trava; ocupada → <c>null</c>.</summary>
    public static async Task<AdvisoryLock?> TryAcquireAsync(PontuaContext context, long key, CancellationToken cancellationToken = default)
    {
        if (!context.Database.IsRelational())
            return new AdvisoryLock(null, key);

        await context.Database.OpenConnectionAsync(cancellationToken);
        var acquired = await context.Database
            .SqlQuery<bool>($"SELECT pg_try_advisory_lock({key}) AS \"Value\"")
            .SingleAsync(cancellationToken);
        if (acquired)
            return new AdvisoryLock(context, key);

        await context.Database.CloseConnectionAsync();
        return null;
    }

    public async ValueTask DisposeAsync()
    {
        if (_context == null || _released)
            return;
        _released = true;
        try
        {
            await _context.Database.SqlQuery<bool>($"SELECT pg_advisory_unlock({_key}) AS \"Value\"").SingleAsync();
        }
        finally
        {
            await _context.Database.CloseConnectionAsync();
        }
    }
}
