namespace Vairas.Notifications.Business.Tests.Services;

/// <summary>
/// Builds the business services with their real command journal and composer over mocked repositories, unit of
/// work, owner clients and mail provider. Nothing here opens a connection. The rows a repository finds are kept in
/// lists; a service adds to them through the mock, as it would add to the database.
/// </summary>
public abstract class BusinessTestBase
{
    protected static readonly DateTimeOffset Start = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    protected const string SchoolName = "Synthetic School";
    protected const string Address = "student@example.test";
    protected const string ContactRevision = "contact-1";
    protected const string Correlation = "unit-correlation";
    protected const string ApplicationOrigin = "https://app.test";

    protected FakeTimeProvider Clock = null!;
    protected DeliveryOptions DeliverySettings = null!;

    protected Guid School;
    protected Guid Admin;
    protected Guid Student;
    protected Guid Teacher;
    protected Guid Enrollment;

    protected Mock<IUnitOfWork> UnitOfWork = null!;
    protected Mock<IUnitOfWorkTransaction> Transaction = null!;
    protected Mock<INotificationTemplateRepository> TemplateRepository = null!;
    protected Mock<INotificationRepository> NotificationRepository = null!;
    protected Mock<IInboxReceiptRepository> InboxRepository = null!;
    protected Mock<IOperationReceiptRepository> ReceiptRepository = null!;
    protected Mock<IWorkQueueRepository> WorkQueue = null!;
    protected Mock<ISourceFactClient> Sources = null!;
    protected Mock<IRecipientScopeClient> Recipients = null!;
    protected Mock<IContactEvidenceClient> Contacts = null!;
    protected Mock<IEmailProvider> Provider = null!;

    protected NotificationCommandJournal Journal = null!;
    protected NotificationTemplateService TemplateService = null!;
    protected NotificationService StatusService = null!;
    protected NotificationComposer Composer = null!;
    protected SourceEventProcessor EventProcessor = null!;
    protected DeliveryProcessor DeliveryProcessor = null!;

    // The rows the repositories find. A service adds to them through the mocks.
    protected List<NotificationTemplate> TemplateRows = null!;
    protected List<Notification> NotificationRows = null!;
    protected List<DeliveryAttempt> AttemptRows = null!;
    protected List<InboxReceipt> InboxRows = null!;
    protected List<OperationReceipt> ReceiptRows = null!;

    // What the services asked the unit of work and the work queue, in call order.
    protected List<(Guid SchoolId, bool Write, bool Delivery)> Transactions = null!;
    protected List<(WorkItem Item, int Seconds)> Deferrals = null!;
    protected int Commits;
    protected int DatabaseClockReads;

    /// <summary>By how much the clock of the database is behind the clock of the service.</summary>
    protected TimeSpan DatabaseLag;

    /// <summary>Runs when a transaction is committed, after the commit was counted.</summary>
    protected Action? OnCommit;

    /// <summary>What the owners answer; a test replaces a reply to describe another state of the world.</summary>
    protected SourceFact? SourceReply;
    protected RecipientScope? ScopeReply;
    protected Func<Guid, ContactEvidence> ContactReply = null!;

    /// <summary>An administrator of the school whose authority was checked a moment ago.</summary>
    protected NotificationActor Administrator =>
        new(School, Admin, true, Clock.GetUtcNow().AddSeconds(20), "verified-session-and-membership");

    [SetUp]
    public void CreateServices()
    {
        Clock = new FakeTimeProvider(Start);
        DeliverySettings = new DeliveryOptions { ApplicationOrigin = ApplicationOrigin + "/" };
        (School, Admin, Student, Teacher, Enrollment) = (
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid()
        );
        (TemplateRows, NotificationRows, AttemptRows, InboxRows, ReceiptRows) = ([], [], [], [], []);
        (Transactions, Deferrals) = ([], []);
        (Commits, DatabaseClockReads, DatabaseLag, OnCommit) = (0, 0, TimeSpan.Zero, null);
        (SourceReply, ScopeReply) = (null, null);
        ContactReply = userId => Contact(userId);

        SetupUnitOfWork();
        SetupTemplateRows();
        SetupNotificationRows();
        SetupReceiptRows();
        SetupOwners();

        Journal = new NotificationCommandJournal(ReceiptRepository.Object);
        TemplateService = new NotificationTemplateService(UnitOfWork.Object, TemplateRepository.Object, Journal, Clock);
        StatusService = new NotificationService(UnitOfWork.Object, NotificationRepository.Object, Journal, Clock);
        Composer = new NotificationComposer(DeliverySettings);
        EventProcessor = new SourceEventProcessor(
            UnitOfWork.Object,
            InboxRepository.Object,
            TemplateRepository.Object,
            NotificationRepository.Object,
            Sources.Object,
            Recipients.Object,
            Contacts.Object,
            Composer,
            DeliverySettings,
            Clock
        );
        DeliveryProcessor = new DeliveryProcessor(
            UnitOfWork.Object,
            NotificationRepository.Object,
            WorkQueue.Object,
            Sources.Object,
            Recipients.Object,
            Contacts.Object,
            Provider.Object,
            DeliverySettings,
            Clock
        );
    }

    /// <summary>A broken rule is told by the kind of the exception and by its message, which names the rule.</summary>
    protected static void AssertRule<TException>(AsyncTestDelegate action, string message)
        where TException : VairasBaseException
    {
        Assert.That(Assert.ThrowsAsync<TException>(action)!.Message, Is.EqualTo(message));
    }

    protected static void AssertRule<TException>(TestDelegate action, string message)
        where TException : VairasBaseException
    {
        Assert.That(Assert.Throws<TException>(action)!.Message, Is.EqualTo(message));
    }

    /// <summary>A practical lesson two days from now that lasts an hour and a half.</summary>
    protected SourceFact LessonFact(Guid sourceId, long revision = 1, string status = SourceStatuses.Scheduled)
    {
        return new(
            School,
            sourceId,
            revision,
            SourceKinds.Lesson,
            status,
            Start.AddDays(2),
            Start.AddDays(2).AddMinutes(90),
            [Enrollment],
            Guid.NewGuid(),
            null,
            null
        );
    }

    protected SourceFact AssessmentFact(
        Guid sourceId,
        long revision = 1,
        string status = SourceStatuses.Recorded,
        string? outcome = AssessmentOutcomes.Passed
    )
    {
        return new(
            School,
            sourceId,
            revision,
            SourceKinds.Assessment,
            status,
            null,
            null,
            [Enrollment],
            null,
            Start.AddHours(-1),
            outcome
        );
    }

    /// <summary>The people School Management names for a source; the answer holds for half a minute.</summary>
    protected RecipientScope Scope(params Guid[] userIds)
    {
        return new(School, SchoolName, 1, userIds, Clock.GetUtcNow().AddSeconds(30), [Teacher]);
    }

    protected ContactEvidence Contact(
        Guid userId,
        bool eligible = true,
        string? address = Address,
        string revision = ContactRevision
    )
    {
        return new(userId, eligible, address, revision, Clock.GetUtcNow().AddSeconds(30));
    }

    /// <summary>The message Scheduling publishes about a practical lesson.</summary>
    protected SourceMessage LessonMessage(
        Guid sourceId,
        string eventType = SourceEvents.LessonScheduled,
        long revision = 1,
        Guid? eventId = null
    )
    {
        var payload = new Dictionary<string, object?>
        {
            ["schoolId"] = School,
            ["lessonId"] = sourceId,
            ["lessonKind"] = LessonKinds.Practical,
            ["teacherId"] = Guid.NewGuid(),
            ["enrollmentId"] = Enrollment,
            ["vehicleId"] = Guid.NewGuid(),
        };
        if (eventType == SourceEvents.LessonCancelled)
        {
            payload["cancelledAt"] = "2026-11-24T11:00:00Z";
        }
        else
        {
            payload["startsAt"] = "2026-11-26T12:00:00Z";
            payload["endsAt"] = "2026-11-26T13:30:00Z";
        }

        if (eventType == SourceEvents.LessonRescheduled)
        {
            payload["previousStartsAt"] = "2026-11-25T12:00:00Z";
            payload["previousEndsAt"] = "2026-11-25T13:30:00Z";
        }

        if (eventType == SourceEvents.LessonCompleted)
        {
            payload["scheduledDurationMinutes"] = 90;
        }

        return Message(SourceProducers.Scheduling, eventType, sourceId, revision, payload, eventId);
    }

    /// <summary>The message Learning Tracking publishes about the result of an assessment.</summary>
    protected SourceMessage AssessmentMessage(
        Guid sourceId,
        string eventType = SourceEvents.AssessmentPassed,
        long revision = 1
    )
    {
        var payload = new Dictionary<string, object?>
        {
            ["schoolId"] = School,
            ["assessmentId"] = sourceId,
            ["enrollmentId"] = Enrollment,
            ["assessedAt"] = "2026-11-24T11:00:00Z",
        };
        return Message(SourceProducers.Learning, eventType, sourceId, revision, payload, null);
    }

    protected SourceMessage Message(
        string producer,
        string eventType,
        Guid sourceId,
        long revision,
        Dictionary<string, object?> payload,
        Guid? eventId
    )
    {
        return new(
            eventId ?? Guid.NewGuid(),
            eventType,
            1,
            producer,
            School,
            sourceId,
            revision,
            Start,
            Correlation,
            JsonSerializer.Serialize(payload)
        );
    }

    /// <summary>A notification about a lesson that waits to be sent to the student.</summary>
    protected Notification AddNotification(
        Guid sourceId,
        NotificationStatus status = NotificationStatus.Pending,
        long sourceRevision = 1,
        NotificationType type = NotificationType.LessonScheduled,
        Guid? recipientUserId = null
    )
    {
        var notification = new Notification
        {
            SchoolId = School,
            NotificationId = Guid.NewGuid(),
            RecipientUserId = recipientUserId ?? Student,
            Type = type,
            Subject = "Your lesson was scheduled",
            Body = "Open the application.",
            DestinationAddress = Address,
            ContactRevision = ContactRevision,
            SourceContext = SourceContexts.Scheduling,
            SourceId = sourceId,
            SourceRevision = sourceRevision,
            SourceEventId = Guid.NewGuid(),
            DispatchKey = Notification.ComputeDispatchKey(
                SourceContexts.Scheduling,
                sourceId,
                sourceRevision,
                type,
                ContactRevision
            ),
            ScheduledAt = Start,
            Status = status,
            AttemptCount = status == NotificationStatus.Pending ? 0 : 1,
            CreatedAt = Start,
            UpdatedAt = Start,
            CorrelationId = Correlation,
        };
        NotificationRows.Add(notification);
        return notification;
    }

    protected DeliveryAttempt AddAttempt(Notification notification, AttemptStatus status)
    {
        var attempt = new DeliveryAttempt
        {
            SchoolId = notification.SchoolId,
            AttemptId = Guid.NewGuid(),
            NotificationId = notification.NotificationId,
            Number = notification.AttemptCount,
            ProviderKey = Notification.ProviderKey(
                notification.SchoolId,
                notification.NotificationId,
                notification.AttemptCount
            ),
            Status = status,
            StartedAt = Start,
        };
        AttemptRows.Add(attempt);
        return attempt;
    }

    private void SetupUnitOfWork()
    {
        Transaction = new Mock<IUnitOfWorkTransaction>();
        Transaction
            .Setup(x => x.CommitAsync(It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                Commits++;
                OnCommit?.Invoke();
                return Task.CompletedTask;
            });
        UnitOfWork = new Mock<IUnitOfWork>();
        UnitOfWork
            .Setup(x => x.BeginTransactionAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .Returns(
                (Guid schoolId, bool write, CancellationToken _) =>
                {
                    Transactions.Add((schoolId, write, false));
                    return Task.FromResult(Transaction.Object);
                }
            );
        UnitOfWork
            .Setup(x => x.BeginDeliveryTransactionAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns(
                (Guid schoolId, CancellationToken _) =>
                {
                    Transactions.Add((schoolId, true, true));
                    return Task.FromResult(Transaction.Object);
                }
            );
        UnitOfWork
            .Setup(x => x.GetDatabaseTimeAsync(It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                DatabaseClockReads++;
                return Task.FromResult(Clock.GetUtcNow() - DatabaseLag);
            });
    }

    private void SetupTemplateRows()
    {
        TemplateRepository = new Mock<INotificationTemplateRepository>();
        TemplateRepository
            .Setup(x => x.ListAsync(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns(
                (Guid schoolId, int limit, CancellationToken _) =>
                    Task.FromResult<IReadOnlyList<NotificationTemplate>>(
                        TemplateRows.Where(x => x.SchoolId == schoolId).Take(limit).ToArray()
                    )
            );
        TemplateRepository
            .Setup(x => x.ListActiveAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns(
                (Guid schoolId, CancellationToken _) =>
                    Task.FromResult<IReadOnlyList<NotificationTemplate>>(
                        TemplateRows.Where(x => x.SchoolId == schoolId && x.Status == TemplateStatus.Active).ToArray()
                    )
            );
        TemplateRepository
            .Setup(x => x.FindAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns(
                (Guid schoolId, Guid templateId, CancellationToken _) =>
                    Task.FromResult(
                        TemplateRows.SingleOrDefault(x => x.SchoolId == schoolId && x.TemplateId == templateId)
                    )
            );
        TemplateRepository
            .Setup(x =>
                x.ActiveExistsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<NotificationType>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (Guid schoolId, NotificationType type, string audience, CancellationToken _) =>
                    Task.FromResult(
                        TemplateRows.Any(x =>
                            x.SchoolId == schoolId
                            && x.Type == type
                            && x.Audience == audience
                            && x.Status == TemplateStatus.Active
                        )
                    )
            );
        TemplateRepository
            .Setup(x => x.Add(It.IsAny<NotificationTemplate>()))
            .Callback((NotificationTemplate template) => TemplateRows.Add(template));
    }

    private void SetupNotificationRows()
    {
        NotificationRepository = new Mock<INotificationRepository>();
        NotificationRepository
            .Setup(x => x.FindAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns(
                (Guid schoolId, Guid notificationId, CancellationToken _) =>
                    Task.FromResult(
                        NotificationRows.SingleOrDefault(x =>
                            x.SchoolId == schoolId && x.NotificationId == notificationId
                        )
                    )
            );
        NotificationRepository
            .Setup(x =>
                x.ListAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<int>(),
                    It.IsAny<DateTimeOffset?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (Guid schoolId, int limit, DateTimeOffset? before, CancellationToken _) =>
                    Task.FromResult<IReadOnlyList<Notification>>(
                        NotificationRows
                            .Where(x => x.SchoolId == schoolId && (before is null || x.CreatedAt < before))
                            .OrderByDescending(x => x.CreatedAt)
                            .Take(limit)
                            .ToArray()
                    )
            );
        NotificationRepository
            .Setup(x =>
                x.ListPendingOfSourceAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (Guid schoolId, string sourceContext, Guid sourceId, CancellationToken _) =>
                    Task.FromResult<IReadOnlyList<Notification>>(
                        NotificationRows
                            .Where(x =>
                                x.SchoolId == schoolId
                                && x.SourceContext == sourceContext
                                && x.SourceId == sourceId
                                && x.Status == NotificationStatus.Pending
                            )
                            .ToArray()
                    )
            );
        NotificationRepository
            .Setup(x =>
                x.ExistsAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>())
            )
            .Returns(
                (Guid schoolId, Guid recipientUserId, string dispatchKey, CancellationToken _) =>
                    Task.FromResult(
                        NotificationRows.Any(x =>
                            x.SchoolId == schoolId
                            && x.RecipientUserId == recipientUserId
                            && x.DispatchKey == dispatchKey
                        )
                    )
            );
        NotificationRepository
            .Setup(x => x.Add(It.IsAny<Notification>()))
            .Callback((Notification notification) => NotificationRows.Add(notification));
        NotificationRepository
            .Setup(x => x.FindLatestAttemptAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns(
                (Guid schoolId, Guid notificationId, CancellationToken _) =>
                    Task.FromResult(
                        AttemptRows
                            .Where(x => x.SchoolId == schoolId && x.NotificationId == notificationId)
                            .OrderByDescending(x => x.Number)
                            .FirstOrDefault()
                    )
            );
        NotificationRepository
            .Setup(x => x.AddAttempt(It.IsAny<DeliveryAttempt>()))
            .Callback((DeliveryAttempt attempt) => AttemptRows.Add(attempt));
        WorkQueue = new Mock<IWorkQueueRepository>();
        WorkQueue
            .Setup(x => x.DeferAsync(It.IsAny<WorkItem>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns(
                (WorkItem item, int seconds, CancellationToken _) =>
                {
                    Deferrals.Add((item, seconds));
                    return Task.CompletedTask;
                }
            );
    }

    private void SetupReceiptRows()
    {
        ReceiptRepository = new Mock<IOperationReceiptRepository>();
        ReceiptRepository
            .Setup(x => x.FindAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns(
                (Guid schoolId, Guid operationId, CancellationToken _) =>
                    Task.FromResult(
                        ReceiptRows.SingleOrDefault(x => x.SchoolId == schoolId && x.OperationId == operationId)
                    )
            );
        ReceiptRepository
            .Setup(x => x.Add(It.IsAny<OperationReceipt>()))
            .Callback((OperationReceipt receipt) => ReceiptRows.Add(receipt));
        InboxRepository = new Mock<IInboxReceiptRepository>();
        InboxRepository
            .Setup(x =>
                x.FindAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())
            )
            .Returns(
                (Guid schoolId, string producer, Guid eventId, CancellationToken _) =>
                    Task.FromResult(
                        InboxRows.SingleOrDefault(x =>
                            x.SchoolId == schoolId && x.Producer == producer && x.EventId == eventId
                        )
                    )
            );
        InboxRepository
            .Setup(x => x.Add(It.IsAny<InboxReceipt>()))
            .Callback((InboxReceipt receipt) => InboxRows.Add(receipt));
    }

    private void SetupOwners()
    {
        Sources = new Mock<ISourceFactClient>();
        Sources
            .Setup(x =>
                x.FindSourceAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())
            )
            .Returns(() => Task.FromResult(SourceReply));
        Recipients = new Mock<IRecipientScopeClient>();
        Recipients
            .Setup(x => x.GetRecipientsAsync(It.IsAny<SourceFact>(), It.IsAny<CancellationToken>()))
            .Returns(() => Task.FromResult(ScopeReply ?? Scope(Student)));
        Contacts = new Mock<IContactEvidenceClient>();
        Contacts
            .Setup(x => x.GetContactAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns((Guid userId, CancellationToken _) => Task.FromResult(ContactReply(userId)));
        Provider = new Mock<IEmailProvider>();
    }
}
