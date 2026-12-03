using Microsoft.Extensions.Logging;

namespace Pontua.Tests.Support;

/// <summary>Logger que guarda as mensagens formatadas (para conferir que nada sensível vai ao log — SC-005).</summary>
internal sealed class ListLogger<T> : ILogger<T>
{
    public List<string> Messages { get; } = new();

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        Messages.Add(formatter(state, exception) + (exception == null ? string.Empty : " | " + exception.Message));
    }

    public string All => string.Join("\n", Messages);
}
