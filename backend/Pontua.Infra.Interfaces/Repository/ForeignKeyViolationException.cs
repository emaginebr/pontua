namespace Pontua.Infra.Interfaces.Repository;

/// <summary>
/// Violação de chave estrangeira no banco (ex.: excluir uma região que outra transação acabou de usar). O Domain a
/// traduz para a resposta da regra de negócio (409), sem depender do provedor.
/// </summary>
public class ForeignKeyViolationException : Exception
{
    public ForeignKeyViolationException(string? constraintName, Exception? innerException = null)
        : base($"Violação de chave estrangeira{(constraintName == null ? string.Empty : $" ({constraintName})")}.", innerException)
    {
        ConstraintName = constraintName;
    }

    /// <summary>Nome da restrição violada, quando informado pelo banco.</summary>
    public string? ConstraintName { get; }
}
