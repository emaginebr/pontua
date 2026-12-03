namespace Pontua.Infra.Interfaces.Repository;

/// <summary>Transação de banco compartilhada pelos repositórios da requisição.</summary>
public interface IUnitOfWork
{
    bool HasActiveTransaction { get; }
    Task BeginTransactionAsync();
    Task CommitAsync();
    Task RollbackAsync();

    /// <summary>
    /// Agenda uma ação para depois do commit da transação corrente (005: chamadas ao provedor de pagamento nunca com a
    /// trava retida). Rollback descarta as ações. Falhas são registradas em log e não desfazem o commit.
    /// Sem transação aberta, a ação é executada pelo próximo commit (ou descartada no próximo rollback).
    /// </summary>
    void AfterCommit(Func<Task> action);
}
