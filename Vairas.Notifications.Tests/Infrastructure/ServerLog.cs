namespace Vairas.Notifications.Tests.Infrastructure;

/// <summary>
/// Keeps the warnings and errors the service under test logged. A failed test prints them, so the reason for an
/// unexpected response is visible in the test output.
/// </summary>
public sealed class ServerLog : ILoggerProvider
{
    private readonly ConcurrentQueue<string> entries = new();

    public ILogger CreateLogger(string categoryName)
    {
        return new ServerLogWriter(categoryName, entries);
    }

    /// <summary>Returns what was logged since the previous call and forgets it.</summary>
    public IReadOnlyList<string> TakeAll()
    {
        var taken = new List<string>();
        while (entries.TryDequeue(out var entry))
        {
            taken.Add(entry);
        }

        return taken;
    }

    /// <summary>Called after every test: prints the server log of a failed test and clears it for the next one.</summary>
    public void WriteIfTestFailed()
    {
        var taken = TakeAll();
        if (TestContext.CurrentContext.Result.Outcome.Status != TestStatus.Failed)
        {
            return;
        }

        foreach (var entry in taken)
        {
            TestContext.Out.WriteLine("[server] " + entry);
        }
    }

    public void Dispose() { }
}
