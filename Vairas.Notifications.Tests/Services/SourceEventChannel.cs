namespace Vairas.Notifications.Tests.Services;

/// <summary>
/// How a message of a neighbour reaches Notifications in a test with several real services: through the broker
/// and the inbox worker when <c>VAIRAS_TEST_SERVICEBUS_CONNECTION</c> names one, otherwise straight to the
/// processor the worker would call.
/// </summary>
public sealed class SourceEventChannel(
    IServiceProvider services,
    TestDatabase database,
    NotificationBusOptions options,
    InboxWorker? worker,
    ServiceBusClient? client
) : IAsyncDisposable
{
    public static async Task<SourceEventChannel> CreateAsync(IServiceProvider services, TestDatabase database)
    {
        var options = new NotificationBusOptions { Enabled = true, Subscription = "notifications-six" };
        var connection = Environment.GetEnvironmentVariable("VAIRAS_TEST_SERVICEBUS_CONNECTION");
        if (string.IsNullOrWhiteSpace(connection))
        {
            return new(services, database, options, null, null);
        }

        options.ConnectionString = connection;
        var worker = new InboxWorker(
            services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(options),
            NullLogger<InboxWorker>.Instance
        );
        await worker.StartAsync(default);
        return new(services, database, options, worker, new ServiceBusClient(connection));
    }

    /// <summary>Delivers the message and returns when Notifications has handled it.</summary>
    public async Task DeliverAsync(SourceMessage message)
    {
        if (client is null)
        {
            await using var scope = services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ISourceEventProcessor>().ProcessAsync(message, default);
            return;
        }

        await using var sender = client.CreateSender(
            message.Producer == SourceProducers.Scheduling ? options.SchedulingTopic : options.LearningTopic
        );
        await sender.SendMessageAsync(Workers.BrokerTests.ToMessage(message));
        await Workers.BrokerTests.Wait(async () =>
        {
            await using var db = database.OwnerDb();
            return await db.InboxReceipts.AnyAsync(x => x.SchoolId == message.SchoolId && x.EventId == message.EventId);
        });
    }

    public async ValueTask DisposeAsync()
    {
        if (worker is not null)
        {
            await worker.StopAsync(default);
            worker.Dispose();
        }

        if (client is not null)
        {
            await client.DisposeAsync();
        }
    }
}
