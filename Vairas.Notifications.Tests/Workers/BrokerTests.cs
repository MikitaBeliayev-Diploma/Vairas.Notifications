namespace Vairas.Notifications.Tests.Workers;

/// <summary>
/// The inbox worker against a real broker: the Service Bus emulator or a test namespace named in
/// <c>VAIRAS_TEST_SERVICEBUS_CONNECTION</c>. <c>scripts/test-broker.ps1</c> starts the emulator and runs this test.
/// </summary>
[TestFixture, Category("Broker"), NonParallelizable]
public sealed class BrokerTests : SourceEventTestBase
{
    private const string AppliedCounter = "notifications.events.applied";
    private const string DeadLetterCounter = "notifications.events.dead_lettered";
    private const int LeftoverBatch = 50;
    private static readonly TimeSpan LeftoverWait = TimeSpan.FromSeconds(3);

    private long acknowledged;
    private long quarantined;

    [Test]
    public async Task Azure_SDK_consumption_deduplicates_and_dead_letters_poison_without_acknowledging_outages()
    {
        var connection = Environment.GetEnvironmentVariable("VAIRAS_TEST_SERVICEBUS_CONNECTION");
        Assert.That(
            connection,
            Is.Not.Null.And.Not.Empty,
            "Run scripts/test-broker.ps1 with the configured emulator or dedicated test namespace."
        );
        var queue = new WorkQueueRepository(Env.Database.WorkerConnection);
        (acknowledged, quarantined) = (0, 0);
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, observer) =>
        {
            if (
                instrument.Meter.Name == NotificationTelemetry.Name
                && instrument.Name is AppliedCounter or DeadLetterCounter
            )
            {
                observer.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>(
            (instrument, count, _, _) =>
            {
                if (instrument.Name == AppliedCounter)
                {
                    Interlocked.Add(ref acknowledged, count);
                }
                else
                {
                    Interlocked.Add(ref quarantined, count);
                }
            }
        );
        listener.Start();
        var options = new NotificationBusOptions
        {
            Enabled = true,
            ConnectionString = connection!,
            MaxDeliveryCount = 3,
        };
        await using var client = new ServiceBusClient(connection);
        await DiscardLeftoversAsync(client, options);
        var worker = CreateWorker(options);
        await worker.StartAsync(default);
        await using var sender = client.CreateSender(options.SchedulingTopic);
        var message = LessonEvent() with { CorrelationId = "broker-fixture" };
        try
        {
            await sender.SendMessageAsync(ToMessage(message));
            await Wait(async () => await InboxReceiptAsync(message) is not null);
            await Wait(() => Task.FromResult(Interlocked.Read(ref acknowledged) == 1));
            await sender.SendMessageAsync(ToMessage(message));
            await Wait(() => Task.FromResult(Interlocked.Read(ref acknowledged) == 2));
            await Wait(async () => (await queue.GetStatsAsync(default)).Pending == 2);
            var changed = message with { CorrelationId = "changed-envelope" };
            await sender.SendMessageAsync(ToMessage(changed));
            worker = await InspectDeadLetterAsync(1, worker, client, options);
            var poison = ToMessage(message with { EventId = Guid.NewGuid() });
            poison.ApplicationProperties["producer"] = SourceProducers.Learning;
            await sender.SendMessageAsync(poison);
            worker = await InspectDeadLetterAsync(2, worker, client, options);
            Env.Dependencies.Available = false;
            var unavailable = message with { EventId = Guid.NewGuid() };
            await sender.SendMessageAsync(ToMessage(unavailable));
            await Wait(() => Task.FromResult(Interlocked.Read(ref quarantined) == 3));
            await worker.StopAsync(default);
            Assert.That(await InboxReceiptAsync(unavailable), Is.Null);
            Assert.That(Env.Submissions, Is.Zero);
            Assert.That((await queue.GetStatsAsync(default)).Pending, Is.EqualTo(2));
            // Redrive the exact original message after repairing its dependency; receipt commits before ACK.
            await using (
                var dead = client.CreateReceiver(
                    options.SchedulingTopic,
                    options.Subscription,
                    new() { SubQueue = SubQueue.DeadLetter }
                )
            )
            {
                var rejected = await dead.ReceiveMessageAsync(TimeSpan.FromSeconds(5));
                Assert.That(rejected, Is.Not.Null);
                Assert.That(rejected!.MessageId, Is.EqualTo(unavailable.EventId.ToString("D")));
                Env.Dependencies.Available = true;
                await sender.SendMessageAsync(ToMessage(unavailable));
                await dead.CompleteMessageAsync(rejected);
            }

            worker.Dispose();
            worker = CreateWorker(options);
            await worker.StartAsync(default);
            await Wait(async () => await InboxReceiptAsync(unavailable) is not null);
            await Wait(() => Task.FromResult(Interlocked.Read(ref acknowledged) == 3));
            Assert.That((await queue.GetStatsAsync(default)).Pending, Is.EqualTo(2));
        }
        finally
        {
            await worker.StopAsync(default);
            worker.Dispose();
        }
    }

    public static ServiceBusMessage ToMessage(SourceMessage message)
    {
        var result = new ServiceBusMessage(BinaryData.FromString(message.Payload))
        {
            MessageId = message.EventId.ToString("D"),
            Subject = message.EventType,
            CorrelationId = message.CorrelationId,
            ContentType = "application/json",
        };
        result.ApplicationProperties["eventId"] = message.EventId.ToString("D");
        result.ApplicationProperties["eventType"] = message.EventType;
        result.ApplicationProperties["eventVersion"] = message.EventVersion;
        result.ApplicationProperties["producer"] = message.Producer;
        result.ApplicationProperties["aggregateId"] = message.SourceId.ToString("D");
        result.ApplicationProperties["aggregateVersion"] = message.SourceRevision;
        result.ApplicationProperties["occurredAt"] = message.OccurredAt.ToString("O");
        result.ApplicationProperties["correlationId"] = message.CorrelationId;
        return result;
    }

    public static async Task Wait(Func<Task<bool>> condition)
    {
        var until = DateTimeOffset.UtcNow.AddSeconds(45);
        while (DateTimeOffset.UtcNow < until)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(200);
        }

        Assert.Fail("Expected broker processing outcome was not observed.");
    }

    /// <summary>
    /// Empties the subscription this test reads. A topic copies every message to each of its subscriptions, so a
    /// test that used the same broker through another subscription has left its messages in this one.
    /// </summary>
    private static async Task DiscardLeftoversAsync(ServiceBusClient client, NotificationBusOptions options)
    {
        foreach (var topic in new[] { options.SchedulingTopic, options.LearningTopic })
        {
            foreach (var queue in new[] { SubQueue.None, SubQueue.DeadLetter })
            {
                await using var receiver = client.CreateReceiver(
                    topic,
                    options.Subscription,
                    new() { SubQueue = queue, ReceiveMode = ServiceBusReceiveMode.ReceiveAndDelete }
                );
                IReadOnlyList<ServiceBusReceivedMessage> leftovers;
                do
                {
                    leftovers = await receiver.ReceiveMessagesAsync(LeftoverBatch, LeftoverWait);
                } while (leftovers.Count > 0);
            }
        }
    }

    /// <summary>The worker of the service under test, reading from the broker of the test.</summary>
    private InboxWorker CreateWorker(NotificationBusOptions options)
    {
        return new(
            Env.Factory.Services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(options),
            NullLogger<InboxWorker>.Instance
        );
    }

    /// <summary>
    /// Waits until the worker has rejected <paramref name="expected"/> messages and looks at the newest one in the
    /// dead-letter queue. Returns the worker that runs afterwards.
    /// </summary>
    private async Task<InboxWorker> InspectDeadLetterAsync(
        long expected,
        InboxWorker worker,
        ServiceBusClient client,
        NotificationBusOptions options
    )
    {
        await Wait(() => Task.FromResult(Interlocked.Read(ref quarantined) == expected));
        // The local emulator faults its message cursor when active and DLQ receivers overlap.
        // Inspect retained messages with the consumer stopped; live Azure concurrency is a release check.
        await worker.StopAsync(default);
        await using (
            var dead = client.CreateReceiver(
                options.SchedulingTopic,
                options.Subscription,
                new() { SubQueue = SubQueue.DeadLetter }
            )
        )
        {
            var rejected = await dead.ReceiveMessageAsync(TimeSpan.FromSeconds(5));
            Assert.That(rejected, Is.Not.Null);
            Assert.That(rejected!.DeadLetterReason, Is.EqualTo("NotificationsProcessingFailed"));
            await dead.CompleteMessageAsync(rejected);
        }

        worker.Dispose();
        var restarted = CreateWorker(options);
        await restarted.StartAsync(default);
        return restarted;
    }
}
