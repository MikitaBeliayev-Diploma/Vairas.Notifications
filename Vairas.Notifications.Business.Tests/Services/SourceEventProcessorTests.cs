namespace Vairas.Notifications.Business.Tests.Services;

[TestFixture, Category("Unit")]
public sealed class SourceEventProcessorTests : BusinessTestBase
{
    private Guid lesson;

    [SetUp]
    public void CreateLesson()
    {
        lesson = Guid.NewGuid();
        SourceReply = LessonFact(lesson);
        ScopeReply = Scope(Student, Teacher);
    }

    [Test]
    public async Task A_scheduled_lesson_prepares_a_notice_and_a_reminder_for_every_recipient()
    {
        var message = LessonMessage(lesson);

        await EventProcessor.ProcessAsync(message, default);

        var receipt = InboxRows.Single();
        Assert.Multiple(() =>
        {
            Assert.That(NotificationRows, Has.Count.EqualTo(4));
            Assert.That(
                NotificationRows.Where(x => x.RecipientUserId == Student).Select(x => x.Type),
                Is.EquivalentTo(new[] { NotificationType.LessonScheduled, NotificationType.LessonReminder })
            );
            Assert.That(
                NotificationRows.Where(x => x.RecipientUserId == Teacher).Select(x => x.Type),
                Is.EquivalentTo(new[] { NotificationType.LessonScheduled, NotificationType.LessonReminder })
            );
            Assert.That(NotificationRows.All(x => x.SourceEventId == message.EventId), Is.True);
            Assert.That(
                NotificationRows
                    .Single(x => x.RecipientUserId == Student && x.Type == NotificationType.LessonReminder)
                    .ScheduledAt,
                Is.EqualTo(Start.AddDays(1))
            );
            Assert.That(receipt.Outcome, Is.EqualTo(InboxOutcome.Applied));
            Assert.That(receipt.OutcomeCode, Is.EqualTo(OutcomeCodes.Prepared));
            Assert.That(receipt.Producer, Is.EqualTo(SourceContexts.Scheduling));
            Assert.That(receipt.PayloadHash, Is.EqualTo(SourceMessagePolicy.ValidateAndHash(message)));
            Assert.That(receipt.SourceRevision, Is.EqualTo(1));
            Assert.That(Transactions, Has.Count.EqualTo(2), "The owners are asked between two short transactions.");
            Assert.That(Transactions.All(x => x.Delivery), Is.True);
            Assert.That(Commits, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task A_repeated_event_asks_nobody_and_changes_nothing()
    {
        var message = LessonMessage(lesson);
        await EventProcessor.ProcessAsync(message, default);
        Sources.Invocations.Clear();

        await EventProcessor.ProcessAsync(message, default);

        Assert.Multiple(() =>
        {
            Assert.That(Sources.Invocations, Is.Empty);
            Assert.That(NotificationRows, Has.Count.EqualTo(4));
            Assert.That(InboxRows, Has.Count.EqualTo(1));
            Assert.That(Commits, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task An_event_id_that_comes_back_with_another_content_is_rejected()
    {
        var message = LessonMessage(lesson);
        await EventProcessor.ProcessAsync(message, default);

        AssertRule<ConflictException>(
            async () => await EventProcessor.ProcessAsync(message with { CorrelationId = "another-request" }, default),
            ErrorMessages.EventIdReused
        );
        Assert.That(InboxRows, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task An_event_that_another_worker_applied_meanwhile_is_not_applied_twice()
    {
        var message = LessonMessage(lesson);
        // The receipt appears while the owners are being asked, as if another worker had been faster.
        Contacts
            .Setup(x => x.GetContactAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns(
                (Guid userId, CancellationToken _) =>
                {
                    if (InboxRows.Count == 0)
                    {
                        InboxRows.Add(
                            new()
                            {
                                SchoolId = School,
                                Producer = SourceContexts.Scheduling,
                                EventId = message.EventId,
                                PayloadHash = SourceMessagePolicy.ValidateAndHash(message),
                                SourceId = lesson,
                            }
                        );
                    }

                    return Task.FromResult(Contact(userId));
                }
            );

        await EventProcessor.ProcessAsync(message, default);

        Assert.Multiple(() =>
        {
            Assert.That(NotificationRows, Is.Empty);
            Assert.That(InboxRows, Has.Count.EqualTo(1));
            Assert.That(Commits, Is.Zero);
        });
    }

    [Test]
    public void An_event_that_is_ahead_of_its_source_is_left_for_a_later_delivery()
    {
        var message = LessonMessage(lesson, revision: 2);

        AssertRule<ServiceUnavailableException>(
            async () => await EventProcessor.ProcessAsync(message, default),
            ErrorMessages.SourceBehindEvent
        );
        Assert.That(InboxRows, Is.Empty);
        Assert.That(Commits, Is.Zero);
    }

    [Test]
    public void A_source_that_answers_about_something_else_is_not_believed()
    {
        SourceReply = LessonFact(Guid.NewGuid());

        Assert.ThrowsAsync<ServiceUnavailableException>(async () =>
            await EventProcessor.ProcessAsync(LessonMessage(lesson), default)
        );
        Assert.That(InboxRows, Is.Empty);
    }

    [Test]
    public async Task A_removed_source_withdraws_its_waiting_notifications()
    {
        var waiting = AddNotification(lesson);
        var sent = AddNotification(lesson, NotificationStatus.Sent);
        var ofAnotherLesson = AddNotification(Guid.NewGuid());
        SourceReply = null;

        await EventProcessor.ProcessAsync(LessonMessage(lesson), default);

        var receipt = InboxRows.Single();
        Assert.Multiple(() =>
        {
            Assert.That(waiting.Status, Is.EqualTo(NotificationStatus.Cancelled));
            Assert.That(waiting.Revision, Is.EqualTo(2));
            Assert.That(sent.Status, Is.EqualTo(NotificationStatus.Sent));
            Assert.That(ofAnotherLesson.Status, Is.EqualTo(NotificationStatus.Pending));
            Assert.That(receipt.Outcome, Is.EqualTo(InboxOutcome.Ignored));
            Assert.That(receipt.OutcomeCode, Is.EqualTo(OutcomeCodes.StaleOrRemovedSource));
            Assert.That(Recipients.Invocations, Is.Empty, "Nobody is asked about recipients of a source that is gone.");
            Assert.That(Commits, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task A_stale_event_withdraws_only_what_is_older_than_the_source()
    {
        var older = AddNotification(lesson, sourceRevision: 2);
        var current = AddNotification(lesson, sourceRevision: 3);
        SourceReply = LessonFact(lesson, revision: 3);

        await EventProcessor.ProcessAsync(LessonMessage(lesson, revision: 2), default);

        Assert.Multiple(() =>
        {
            Assert.That(older.Status, Is.EqualTo(NotificationStatus.Cancelled));
            Assert.That(current.Status, Is.EqualTo(NotificationStatus.Pending));
            Assert.That(InboxRows.Single().OutcomeCode, Is.EqualTo(OutcomeCodes.StaleOrRemovedSource));
            Assert.That(NotificationRows, Has.Count.EqualTo(2), "A stale event prepares nothing.");
        });
    }

    [Test]
    public async Task A_lesson_that_took_place_withdraws_its_notifications_and_prepares_none()
    {
        var reminder = AddNotification(lesson, type: NotificationType.LessonReminder);
        SourceReply = LessonFact(lesson, status: SourceStatuses.Completed);

        await EventProcessor.ProcessAsync(LessonMessage(lesson, SourceEvents.LessonCompleted), default);

        var receipt = InboxRows.Single();
        Assert.Multiple(() =>
        {
            Assert.That(reminder.Status, Is.EqualTo(NotificationStatus.Cancelled));
            Assert.That(NotificationRows, Has.Count.EqualTo(1));
            Assert.That(receipt.Outcome, Is.EqualTo(InboxOutcome.Applied));
            Assert.That(receipt.OutcomeCode, Is.EqualTo(OutcomeCodes.Invalidated));
        });
    }

    [Test]
    public async Task A_cancelled_lesson_replaces_the_reminder_by_a_notice_of_cancellation()
    {
        var reminder = AddNotification(lesson, type: NotificationType.LessonReminder);
        SourceReply = LessonFact(lesson, revision: 2, status: SourceStatuses.Cancelled);
        ScopeReply = Scope(Student);

        await EventProcessor.ProcessAsync(LessonMessage(lesson, SourceEvents.LessonCancelled, revision: 2), default);

        Assert.Multiple(() =>
        {
            Assert.That(reminder.Status, Is.EqualTo(NotificationStatus.Cancelled));
            Assert.That(
                NotificationRows.Where(x => x.Status == NotificationStatus.Pending).Select(x => x.Type),
                Is.EqualTo(new[] { NotificationType.LessonCancelled }),
                "A cancelled lesson gets a notice and no reminder."
            );
            Assert.That(InboxRows.Single().OutcomeCode, Is.EqualTo(OutcomeCodes.Prepared));
        });
    }

    [Test]
    public async Task The_time_of_a_withdrawal_never_precedes_the_last_change_of_the_notification()
    {
        var waiting = AddNotification(lesson);
        waiting.UpdatedAt = Start.AddSeconds(10);
        DatabaseLag = TimeSpan.FromMinutes(1);
        SourceReply = null;

        await EventProcessor.ProcessAsync(LessonMessage(lesson), default);

        Assert.Multiple(() =>
        {
            Assert.That(waiting.Status, Is.EqualTo(NotificationStatus.Cancelled));
            Assert.That(waiting.UpdatedAt, Is.EqualTo(Start.AddSeconds(10)));
        });
    }

    [Test]
    public async Task A_recipient_who_may_not_be_written_to_gets_nothing()
    {
        ContactReply = userId =>
            Contact(userId, eligible: userId == Teacher, address: userId == Teacher ? Address : null);

        await EventProcessor.ProcessAsync(LessonMessage(lesson), default);

        Assert.Multiple(() =>
        {
            Assert.That(NotificationRows.Select(x => x.RecipientUserId).Distinct(), Is.EqualTo(new[] { Teacher }));
            Assert.That(InboxRows.Single().OutcomeCode, Is.EqualTo(OutcomeCodes.Prepared));
        });
    }

    [Test]
    public async Task A_notification_that_already_exists_is_not_prepared_again()
    {
        ScopeReply = Scope(Student);
        var existing = AddNotification(lesson);

        await EventProcessor.ProcessAsync(LessonMessage(lesson), default);

        Assert.Multiple(() =>
        {
            Assert.That(NotificationRows, Has.Count.EqualTo(2));
            Assert.That(NotificationRows.Count(x => x.Type == NotificationType.LessonScheduled), Is.EqualTo(1));
            Assert.That(existing.Status, Is.EqualTo(NotificationStatus.Pending));
        });
    }

    [Test]
    public async Task A_result_of_an_assessment_is_announced_once_and_never_reminded_of()
    {
        var assessment = Guid.NewGuid();
        SourceReply = AssessmentFact(assessment);
        ScopeReply = Scope(Student);

        await EventProcessor.ProcessAsync(AssessmentMessage(assessment), default);

        var notification = NotificationRows.Single();
        Assert.Multiple(() =>
        {
            Assert.That(notification.Type, Is.EqualTo(NotificationType.AssessmentPassed));
            Assert.That(notification.SourceContext, Is.EqualTo(SourceContexts.LearningTracking));
            Assert.That(InboxRows.Single().Producer, Is.EqualTo(SourceContexts.LearningTracking));
        });
    }

    [Test]
    public void Answers_of_the_owners_that_grew_old_stop_the_event()
    {
        // The contact service answers so slowly that the other answers are no longer fresh.
        ContactReply = userId =>
        {
            Clock.Advance(TimeSpan.FromSeconds(16));
            return Contact(userId);
        };

        AssertRule<ServiceUnavailableException>(
            async () => await EventProcessor.ProcessAsync(LessonMessage(lesson), default),
            ErrorMessages.EvidenceExpired
        );
        Assert.That(InboxRows, Is.Empty);
        Assert.That(Commits, Is.Zero);
    }

    [Test]
    public void A_scope_with_more_recipients_than_allowed_is_not_believed()
    {
        DeliverySettings.MaxRecipients = 1;

        Assert.ThrowsAsync<ServiceUnavailableException>(async () =>
            await EventProcessor.ProcessAsync(LessonMessage(lesson), default)
        );
        Assert.That(Contacts.Invocations, Is.Empty);
    }

    [Test]
    public void A_message_that_is_not_valid_is_rejected_before_anything_is_read()
    {
        AssertRule<BadRequestException>(
            async () => await EventProcessor.ProcessAsync(LessonMessage(lesson) with { EventVersion = 2 }, default),
            ErrorMessages.EventEnvelopeNotValid
        );
        Assert.That(Transactions, Is.Empty);
    }
}
