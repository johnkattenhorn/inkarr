using Microsoft.Extensions.Logging;

namespace Inkarr.Infrastructure.Observability;

public sealed class RingBufferLoggerProvider(InMemoryLogRingBuffer buffer, TimeProvider clock) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new RingLogger(categoryName, buffer, clock);

    public void Dispose()
    {
    }

    private sealed class RingLogger(string category, InMemoryLogRingBuffer buffer, TimeProvider clock) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var message = formatter(state, exception);
            if (exception is not null)
            {
                message = $"{message} ({exception.GetType().Name}: {exception.Message})";
            }

            buffer.Add(clock.GetUtcNow(), logLevel.ToString(), category, message);
        }
    }
}
