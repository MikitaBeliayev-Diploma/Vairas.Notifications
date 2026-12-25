namespace Vairas.Notifications.Tests;

/// <summary>
/// One API host and one PostgreSQL container for all integration tests of a run. It starts when the first
/// integration test asks for it, so a run of unit tests alone needs no Docker.
/// </summary>
[SetUpFixture]
public sealed class SharedTestEnvironment
{
    private static readonly Lazy<Task<TestEnvironment>> Environment = new(StartAsync);

    public static Task<TestEnvironment> GetAsync()
    {
        return Environment.Value;
    }

    [OneTimeTearDown]
    public async Task Stop()
    {
        if (Environment.IsValueCreated)
        {
            await (await Environment.Value).DisposeAsync();
        }
    }

    private static async Task<TestEnvironment> StartAsync()
    {
        var environment = new TestEnvironment();
        await environment.StartAsync();
        return environment;
    }
}
