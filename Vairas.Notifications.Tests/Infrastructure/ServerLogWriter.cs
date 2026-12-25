namespace Vairas.Notifications.Tests.Infrastructure;

public sealed class ServerLogWriter(string category, ConcurrentQueue<string> entries) : ILogger
{
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        return null;
    }

    public bool IsEnabled(LogLevel logLevel)
    {
        return logLevel >= LogLevel.Warning;
    }

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter
    )
    {
        if (!IsEnabled(logLevel))
        {
            return;
        }

        var text = $"{logLevel} {category}: {formatter(state, exception)}";
        entries.Enqueue(exception is null ? text : text + Environment.NewLine + exception);
    }
}
