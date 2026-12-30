using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Ledger.Tests;

/// <summary>Collects the log lines about operations and unexpected errors.</summary>
internal sealed class OperationLogProvider : ILoggerProvider
{
    public ConcurrentQueue<string> Lines { get; } = new();

    public ILogger CreateLogger(string categoryName) =>
        new Logger(categoryName.StartsWith("Ledger.Features.") || categoryName.StartsWith("Host.") ? Lines : null);

    public void Dispose()
    {
    }

    private sealed class Logger(ConcurrentQueue<string>? lines) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => lines is not null;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => lines?.Enqueue(formatter(state, exception));
    }
}
