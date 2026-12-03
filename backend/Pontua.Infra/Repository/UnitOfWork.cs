using System.Data;
using Pontua.Infra.Context;
using Pontua.Infra.Interfaces.Repository;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace Pontua.Infra.Repository;

public class UnitOfWork : IUnitOfWork
{
    private readonly PontuaContext _context;
    private readonly ILogger<UnitOfWork> _logger;
    private readonly List<Func<Task>> _afterCommit = new();
    private IDbContextTransaction? _transaction;

    public UnitOfWork(PontuaContext context, ILogger<UnitOfWork> logger)
    {
        _context = context;
        _logger = logger;
    }

    public bool HasActiveTransaction => _transaction != null;

    public async Task BeginTransactionAsync()
    {
        if (_transaction != null)
            throw new InvalidOperationException("Já existe uma transação aberta.");
        _transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
    }

    public async Task CommitAsync()
    {
        if (_transaction == null) return;
        await _transaction.CommitAsync();
        await _transaction.DisposeAsync();
        _transaction = null;

        var actions = _afterCommit.ToList();
        _afterCommit.Clear();
        foreach (var action in actions)
        {
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Ação pós-commit falhou (o commit foi mantido).");
            }
        }
    }

    public async Task RollbackAsync()
    {
        _afterCommit.Clear();
        if (_transaction == null) return;
        await _transaction.RollbackAsync();
        await _transaction.DisposeAsync();
        _transaction = null;
        _context.ChangeTracker.Clear();
    }

    public void AfterCommit(Func<Task> action) => _afterCommit.Add(action);
}
