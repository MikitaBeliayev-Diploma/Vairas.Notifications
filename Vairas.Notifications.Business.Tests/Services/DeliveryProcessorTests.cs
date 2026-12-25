namespace Vairas.Notifications.Business.Tests.Services;

[TestFixture, Category("Unit")]
public sealed class DeliveryProcessorTests : BusinessTestBase
{
    private Guid lesson;

    [SetUp]
    public void CreateLesson()
    {
        lesson = Guid.NewGuid();
        SourceReply = LessonFact(lesson);
        ScopeReply = Scope(Student, Teacher);
        Provider
            .Setup(x =>
                x.SubmitAsync(It.IsAny<Notification>(), It.IsAny<DeliveryAttempt>(), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(new ProviderAnswer(SubmissionOutcome.Accepted, "provider-message"));
    }

    [Test]
    public async Task A_due_notification_is_claimed_submitted_once_and_recorded_as_sent()
    {
        var notification = AddNotification(lesson);

        var status = await Process(notification);

        var attempt = AttemptRows.Single();
        Assert.Multiple(() =>
        {
            Assert.That(status, Is.EqualTo(NotificationStatus.Sent));
            Assert.That(notification.Status, Is.EqualTo(NotificationStatus.Sent));
            Assert.That(notification.AttemptCount, Is.EqualTo(1));
            Assert.That(notification.SentAt, Is.EqualTo(Start));
            Assert.That(attempt.Number, Is.EqualTo(1));
            Assert.That(attempt.Status, Is.EqualTo(AttemptStatus.Accepted));
            Assert.That(attempt.ProviderMessageId, Is.EqualTo("provider-message"));
            Assert.That(
                attempt.ProviderKey,
                Is.EqualTo(Notification.ProviderKey(School, notification.NotificationId, 1))
            );
            Assert.That(Commits, Is.EqualTo(2), "The claim is committed before the provider is called.");
            Provider.Verify(x => x.SubmitAsync(notification, attempt, It.IsAny<CancellationToken>()), Times.Once);
        });
    }

    [Test]
    public async Task A_finished_or_missing_notification_is_left_alone()
    {
        var sent = AddNotification(lesson, NotificationStatus.Sent);

        var status = await Process(sent);
        var missing = await DeliveryProcessor.ProcessAsync(new(School, Guid.NewGuid()), default);

        Assert.Multiple(() =>
        {
            Assert.That(status, Is.EqualTo(NotificationStatus.Sent));
            Assert.That(missing, Is.Null);
            Assert.That(Sources.Invocations, Is.Empty);
            Assert.That(Provider.Invocations, Is.Empty);
            Assert.That(Commits, Is.Zero);
        });
    }

    [Test]
    public async Task A_notification_whose_source_changed_is_cancelled_instead_of_sent()
    {
        var notification = AddNotification(lesson);
        SourceReply = LessonFact(lesson, revision: 2);

        var status = await Process(notification);

        Assert.Multiple(() =>
        {
            Assert.That(status, Is.EqualTo(NotificationStatus.Cancelled));
            Assert.That(Recipients.Invocations, Is.Empty);
            Assert.That(Provider.Invocations, Is.Empty);
            Assert.That(AttemptRows, Is.Empty);
        });
    }

    [Test]
    public async Task A_notification_whose_source_is_gone_is_cancelled()
    {
        var notification = AddNotification(lesson);
        SourceReply = null;

        Assert.That(await Process(notification), Is.EqualTo(NotificationStatus.Cancelled));
        Assert.That(Provider.Invocations, Is.Empty);
    }

    [Test]
    public async Task A_recipient_who_left_the_lesson_or_may_not_be_written_to_gets_no_message()
    {
        var left = AddNotification(lesson, recipientUserId: Guid.NewGuid());
        var ineligible = AddNotification(lesson);
        ContactReply = userId => Contact(userId, eligible: false, address: null);

        var afterLeaving = await Process(left);
        var afterRefusal = await Process(ineligible);

        Assert.Multiple(() =>
        {
            Assert.That(afterLeaving, Is.EqualTo(NotificationStatus.Cancelled));
            Assert.That(afterRefusal, Is.EqualTo(NotificationStatus.Cancelled));
            Assert.That(
                Contacts.Invocations,
                Has.Count.EqualTo(1),
                "The address of somebody outside the scope is not asked for."
            );
            Assert.That(Provider.Invocations, Is.Empty);
        });
    }

    [Test]
    public async Task A_new_address_cancels_the_prepared_message_and_prepares_one_to_the_new_address()
    {
        var notification = AddNotification(lesson);
        ContactReply = userId => Contact(userId, address: "new@example.test", revision: "contact-2");

        var status = await Process(notification);

        var replacement = NotificationRows.Single(x => x.NotificationId != notification.NotificationId);
        Assert.Multiple(() =>
        {
            Assert.That(status, Is.EqualTo(NotificationStatus.Cancelled));
            Assert.That(replacement.Status, Is.EqualTo(NotificationStatus.Pending));
            Assert.That(replacement.DestinationAddress, Is.EqualTo("new@example.test"));
            Assert.That(replacement.ContactRevision, Is.EqualTo("contact-2"));
            Assert.That(replacement.Subject, Is.EqualTo(notification.Subject));
            Assert.That(
                Provider.Invocations,
                Is.Empty,
                "The replacement is sent in a later run, after its own checks."
            );
            Assert.That(Commits, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task A_notification_that_is_not_yet_due_stays_as_it_is()
    {
        var reminder = AddNotification(lesson, type: NotificationType.LessonReminder);
        reminder.NextAttemptAt = Start.AddMinutes(1);

        var status = await Process(reminder);

        Assert.Multiple(() =>
        {
            Assert.That(status, Is.EqualTo(NotificationStatus.Pending));
            Assert.That(reminder.Revision, Is.EqualTo(1));
            Assert.That(Provider.Invocations, Is.Empty);
            Assert.That(Commits, Is.Zero);
        });
    }

    [Test]
    public async Task A_rejection_that_may_pass_is_retried_later_and_a_final_one_fails_the_notification()
    {
        var retried = AddNotification(lesson);
        var failed = AddNotification(lesson, type: NotificationType.LessonReminder);
        Provider
            .Setup(x => x.SubmitAsync(retried, It.IsAny<DeliveryAttempt>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProviderAnswer(SubmissionOutcome.RetryableRejection, ErrorCode: "GMAIL_REJECTED"));
        Provider
            .Setup(x => x.SubmitAsync(failed, It.IsAny<DeliveryAttempt>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProviderAnswer(SubmissionOutcome.PermanentRejection, ErrorCode: "GMAIL_SENDER_MISMATCH"));

        var afterRetryable = await Process(retried);
        var afterPermanent = await Process(failed);

        Assert.Multiple(() =>
        {
            Assert.That(afterRetryable, Is.EqualTo(NotificationStatus.Pending));
            Assert.That(retried.NextAttemptAt, Is.EqualTo(Start.AddMinutes(1)));
            Assert.That(retried.FailureCode, Is.EqualTo(FailureCodes.ProviderRejected));
            Assert.That(afterPermanent, Is.EqualTo(NotificationStatus.Failed));
            Assert.That(AttemptRows.Select(x => x.Status), Is.All.EqualTo(AttemptStatus.Rejected));
            Assert.That(
                AttemptRows.Select(x => x.ErrorCode),
                Is.EquivalentTo(new[] { "GMAIL_REJECTED", "GMAIL_SENDER_MISMATCH" })
            );
        });
    }

    [Test]
    public async Task An_unknown_outcome_is_asked_about_and_while_it_stays_unknown_asked_again_later()
    {
        var notification = AddNotification(lesson, NotificationStatus.DeliveryUnknown);
        var attempt = AddAttempt(notification, AttemptStatus.Unknown);
        Provider
            .Setup(x => x.ReconcileAsync(notification, attempt, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new ProviderAnswer(SubmissionOutcome.Unknown, ErrorCode: "GMAIL_RECONCILIATION_INCONCLUSIVE")
            );

        var status = await Process(notification);

        Assert.Multiple(() =>
        {
            Assert.That(status, Is.EqualTo(NotificationStatus.DeliveryUnknown));
            Assert.That(Deferrals, Is.EqualTo(new[] { (new WorkItem(School, notification.NotificationId), 30) }));
            Assert.That(attempt.Status, Is.EqualTo(AttemptStatus.Unknown));
            Assert.That(Commits, Is.Zero);
            Provider.Verify(
                x =>
                    x.SubmitAsync(It.IsAny<Notification>(), It.IsAny<DeliveryAttempt>(), It.IsAny<CancellationToken>()),
                Times.Never,
                "An unknown outcome is never answered by sending again."
            );
        });
    }

    [Test]
    public async Task A_definite_answer_about_an_unknown_outcome_ends_the_delivery()
    {
        var notification = AddNotification(lesson, NotificationStatus.DeliveryUnknown);
        var attempt = AddAttempt(notification, AttemptStatus.Unknown);
        Provider
            .Setup(x => x.ReconcileAsync(notification, attempt, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProviderAnswer(SubmissionOutcome.Accepted, "found-message"));

        var status = await Process(notification);

        Assert.Multiple(() =>
        {
            Assert.That(status, Is.EqualTo(NotificationStatus.Sent));
            Assert.That(attempt.Status, Is.EqualTo(AttemptStatus.Accepted));
            Assert.That(attempt.ProviderMessageId, Is.EqualTo("found-message"));
            Assert.That(Deferrals, Is.Empty);
            Assert.That(Commits, Is.EqualTo(1));
        });
    }

    [Test]
    public void An_unknown_outcome_without_an_attempt_is_a_fault()
    {
        var notification = AddNotification(lesson, NotificationStatus.DeliveryUnknown);

        Assert.ThrowsAsync<InvalidOperationException>(async () => await Process(notification));
    }

    [Test]
    public async Task A_submission_whose_worker_disappeared_becomes_unknown_after_the_timeout()
    {
        var notification = AddNotification(lesson, NotificationStatus.Sending);
        var attempt = AddAttempt(notification, AttemptStatus.Started);
        Clock.Advance(TimeSpan.FromSeconds(DeliverySettings.SendingTimeoutSeconds - 1));

        var early = await Process(notification);
        Clock.Advance(TimeSpan.FromSeconds(1));
        var late = await Process(notification);

        Assert.Multiple(() =>
        {
            Assert.That(early, Is.EqualTo(NotificationStatus.Sending), "The worker may still be at it.");
            Assert.That(late, Is.EqualTo(NotificationStatus.DeliveryUnknown));
            Assert.That(notification.FailureCode, Is.EqualTo(FailureCodes.ProviderOutcomeUnknown));
            Assert.That(attempt.Status, Is.EqualTo(AttemptStatus.Unknown));
            Assert.That(attempt.ErrorCode, Is.EqualTo(AttemptErrorCodes.WorkerInterrupted));
            Assert.That(Provider.Invocations, Is.Empty);
            Assert.That(Commits, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task A_provider_that_does_not_answer_while_the_checks_hold_leaves_the_outcome_unknown()
    {
        var notification = AddNotification(lesson);
        // The address may be used for a moment only, so the provider gets that moment and no more.
        ContactReply = userId => Contact(userId) with { ValidUntil = Clock.GetUtcNow().AddMilliseconds(50) };
        Provider
            .Setup(x =>
                x.SubmitAsync(It.IsAny<Notification>(), It.IsAny<DeliveryAttempt>(), It.IsAny<CancellationToken>())
            )
            .Returns(
                async (Notification _, DeliveryAttempt _, CancellationToken ct) =>
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                    return new ProviderAnswer(SubmissionOutcome.Accepted, "too-late");
                }
            );

        var status = await Process(notification);

        Assert.Multiple(() =>
        {
            Assert.That(status, Is.EqualTo(NotificationStatus.DeliveryUnknown));
            Assert.That(AttemptRows.Single().Status, Is.EqualTo(AttemptStatus.Unknown));
            Assert.That(AttemptRows.Single().ErrorCode, Is.EqualTo(AttemptErrorCodes.SubmissionDeadlineUnknown));
        });
    }

    [Test]
    public async Task Checks_that_ran_out_before_the_call_send_nothing_and_allow_a_later_try()
    {
        var notification = AddNotification(lesson);
        // The commit of the claim takes so long that the answers of the owners are too old to send on.
        OnCommit = () =>
        {
            OnCommit = null;
            Clock.Advance(TimeSpan.FromSeconds(31));
        };

        var status = await Process(notification);

        Assert.Multiple(() =>
        {
            Assert.That(status, Is.EqualTo(NotificationStatus.Pending));
            Assert.That(notification.AttemptCount, Is.EqualTo(1));
            Assert.That(notification.NextAttemptAt, Is.EqualTo(Start.AddSeconds(31).AddMinutes(1)));
            Assert.That(AttemptRows.Single().Status, Is.EqualTo(AttemptStatus.Rejected));
            Assert.That(AttemptRows.Single().ErrorCode, Is.EqualTo(AttemptErrorCodes.AdmissionExpiredBeforeSubmit));
            Assert.That(Provider.Invocations, Is.Empty);
        });
    }

    [Test]
    public void Answers_of_the_owners_that_grew_old_before_the_claim_stop_the_delivery()
    {
        var notification = AddNotification(lesson);
        ContactReply = userId =>
        {
            Clock.Advance(TimeSpan.FromSeconds(31));
            return Contact(userId);
        };

        AssertRule<ServiceUnavailableException>(async () => await Process(notification), ErrorMessages.EvidenceExpired);
        Assert.That(notification.Status, Is.EqualTo(NotificationStatus.Pending));
        Assert.That(AttemptRows, Is.Empty);
    }

    private Task<NotificationStatus?> Process(Notification notification)
    {
        return DeliveryProcessor.ProcessAsync(new(notification.SchoolId, notification.NotificationId), default);
    }
}
