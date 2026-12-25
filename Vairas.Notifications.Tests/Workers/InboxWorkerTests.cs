namespace Vairas.Notifications.Tests.Workers;

/// <summary>The inbox worker: it survives a broker it cannot reach and trusts only a consistent message envelope.</summary>
[TestFixture, Category("Unit")]
public sealed class InboxWorkerTests
{
    [Test]
    public async Task Broker_bootstrap_failure_is_retried_without_faulting_the_host()
    {
        using var provider = new ServiceCollection().BuildServiceProvider();
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var logger = new Mock<ILogger<InboxWorker>>();
        logger.Setup(x => x.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        logger
            .Setup(x =>
                x.Log(
                    LogLevel.Error,
                    It.IsAny<EventId>(),
                    It.IsAny<It.IsAnyType>(),
                    It.IsAny<Exception?>(),
                    (Func<It.IsAnyType, Exception?, string>)It.IsAny<object>()
                )
            )
            .Callback(() => failed.TrySetResult());
        using var worker = new InboxWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(
                new NotificationBusOptions { Enabled = true, ConnectionString = "invalid-test-configuration" }
            ),
            logger.Object
        );

        await worker.StartAsync(default);
        await failed.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.That(worker.ExecuteTask!.IsFaulted, Is.False);
        await worker.StopAsync(default);
    }

    [Test]
    public void Broker_envelope_is_bound_to_producer_event_identity_and_revision()
    {
        var eventId = Guid.NewGuid();
        var lesson = Guid.NewGuid();
        var school = Guid.NewGuid();
        var body = JsonSerializer.Serialize(
            new
            {
                schoolId = school,
                lessonId = lesson,
                lessonKind = LessonKinds.Practical,
                teacherId = Guid.NewGuid(),
                enrollmentId = Guid.NewGuid(),
                vehicleId = Guid.NewGuid(),
                startsAt = "2026-11-26T12:00:00Z",
                endsAt = "2026-11-26T13:30:00Z",
            }
        );

        var decoded = InboxWorker.Decode(Message(eventId, lesson, body), SourceProducers.Scheduling);

        Assert.Multiple(() =>
        {
            Assert.That(
                decoded,
                Is.EqualTo(
                    new SourceMessage(
                        eventId,
                        SourceEvents.LessonScheduled,
                        1,
                        SourceProducers.Scheduling,
                        school,
                        lesson,
                        3,
                        new DateTimeOffset(2026, 11, 24, 12, 0, 0, TimeSpan.Zero),
                        "contract-fixture",
                        body
                    )
                )
            );
            Refused(Message(eventId, lesson, body), SourceProducers.Learning, ErrorMessages.BrokerEnvelopeNotValid);
            Refused(
                Message(eventId, lesson, body, messageId: Guid.NewGuid().ToString("D")),
                SourceProducers.Scheduling,
                ErrorMessages.BrokerEnvelopeNotValid
            );
            Refused(
                Message(eventId, lesson, body, subject: SourceEvents.LessonCancelled),
                SourceProducers.Scheduling,
                ErrorMessages.BrokerEnvelopeNotValid
            );
            Refused(
                Message(eventId, lesson, body, change: headers => headers["aggregateVersion"] = "three"),
                SourceProducers.Scheduling,
                ErrorMessages.BrokerEnvelopeNotValid
            );
            Refused(
                Message(eventId, lesson, body, change: headers => headers.Remove("occurredAt")),
                SourceProducers.Scheduling,
                ErrorMessages.BrokerEnvelopeNotValid
            );
            Refused(
                Message(eventId, lesson, "{\"lessonId\":\"" + lesson + "\"}"),
                SourceProducers.Scheduling,
                ErrorMessages.EventSchoolNotValid
            );
            Refused(
                Message(eventId, Guid.NewGuid(), body),
                SourceProducers.Scheduling,
                ErrorMessages.EventBindingMismatch
            );
            Assert.Catch<JsonException>(() =>
                InboxWorker.Decode(Message(eventId, lesson, "not json"), SourceProducers.Scheduling)
            );
        });
    }

    private static void Refused(ServiceBusReceivedMessage message, string producer, string reason)
    {
        Assert.That(
            Assert.Throws<BadRequestException>(() => InboxWorker.Decode(message, producer))!.Message,
            Is.EqualTo(reason)
        );
    }

    /// <summary>A broker message about a scheduled lesson, as Scheduling publishes it.</summary>
    private static ServiceBusReceivedMessage Message(
        Guid eventId,
        Guid lesson,
        string body,
        string? messageId = null,
        string subject = SourceEvents.LessonScheduled,
        Action<Dictionary<string, object>>? change = null
    )
    {
        var headers = new Dictionary<string, object>
        {
            ["eventId"] = eventId.ToString("D"),
            ["eventType"] = SourceEvents.LessonScheduled,
            ["producer"] = SourceProducers.Scheduling,
            ["eventVersion"] = 1,
            ["aggregateId"] = lesson.ToString("D"),
            ["aggregateVersion"] = 3L,
            ["occurredAt"] = "2026-11-24T12:00:00Z",
            ["correlationId"] = "contract-fixture",
        };
        change?.Invoke(headers);
        return ServiceBusModelFactory.ServiceBusReceivedMessage(
            BinaryData.FromString(body),
            messageId: messageId ?? eventId.ToString("D"),
            subject: subject,
            properties: headers
        );
    }
}
