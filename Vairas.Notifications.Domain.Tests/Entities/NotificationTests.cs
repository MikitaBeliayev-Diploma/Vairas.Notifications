namespace Vairas.Notifications.Domain.Tests.Entities;

[TestFixture, Category("Unit")]
public sealed class NotificationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void Due_claim_increments_attempt_and_acceptance_is_terminal()
    {
        var notification = Pending();

        notification.Begin(1, Now);

        Assert.That(notification.AttemptCount, Is.EqualTo(1));

        notification.Complete(SubmissionOutcome.Accepted, Now.AddSeconds(1));

        Assert.That(notification.Status, Is.EqualTo(NotificationStatus.Sent));
        Assert.That(notification.SentAt, Is.EqualTo(Now.AddSeconds(1)));
        RuleAssert.Throws<UnprocessableEntityException>(
            () => notification.Begin(notification.Revision, Now.AddMinutes(1)),
            ErrorMessages.NotDispatchable
        );
        RuleAssert.Throws<ConflictException>(
            () => notification.Cancel(notification.Revision, Now.AddMinutes(1)),
            ErrorMessages.CancellationTooLate
        );
    }

    [Test]
    public void Unknown_cannot_be_resent_or_cancelled_until_definitive_reconciliation()
    {
        var unknown = Unknown();

        Assert.That(unknown.Status, Is.EqualTo(NotificationStatus.DeliveryUnknown));
        RuleAssert.Throws<UnprocessableEntityException>(
            () => unknown.Begin(unknown.Revision, Now.AddHours(1)),
            ErrorMessages.NotDispatchable
        );
        RuleAssert.Throws<ConflictException>(
            () => unknown.Cancel(unknown.Revision, Now.AddHours(1)),
            ErrorMessages.CancellationTooLate
        );
        RuleAssert.Throws<UnprocessableEntityException>(
            () => unknown.Complete(SubmissionOutcome.RetryableRejection, Now),
            ErrorMessages.DeliveryTransitionNotValid
        );
        RuleAssert.Throws<UnprocessableEntityException>(
            () => unknown.Complete(SubmissionOutcome.Unknown, Now, true),
            ErrorMessages.ReconciliationRequired
        );

        var accepted = Unknown();
        accepted.Complete(SubmissionOutcome.Accepted, Now, true);

        Assert.That(accepted.Status, Is.EqualTo(NotificationStatus.Sent));

        var rejected = Unknown();
        rejected.Complete(SubmissionOutcome.RetryableRejection, Now, true);

        Assert.That(rejected.Status, Is.EqualTo(NotificationStatus.Pending));
    }

    [Test]
    public void Known_rejection_retries_after_one_then_five_minutes_and_exhausts_at_three()
    {
        var notification = Pending();
        notification.Begin(1, Now);
        notification.Complete(SubmissionOutcome.RetryableRejection, Now);

        Assert.That(notification.NextAttemptAt, Is.EqualTo(Now.AddMinutes(1)));
        RuleAssert.Throws<UnprocessableEntityException>(
            () => notification.Begin(notification.Revision, Now.AddSeconds(59)),
            ErrorMessages.NotDispatchable
        );

        notification.Begin(notification.Revision, Now.AddMinutes(1));
        notification.Complete(SubmissionOutcome.RetryableRejection, Now.AddMinutes(1));

        Assert.That(notification.NextAttemptAt, Is.EqualTo(Now.AddMinutes(6)));

        notification.Begin(notification.Revision, Now.AddMinutes(6));
        notification.Complete(SubmissionOutcome.RetryableRejection, Now.AddMinutes(6));

        Assert.That(notification.Status, Is.EqualTo(NotificationStatus.Failed));
        Assert.That(notification.AttemptCount, Is.EqualTo(3));
        RuleAssert.Throws<UnprocessableEntityException>(
            () => notification.Begin(notification.Revision, Now.AddDays(1)),
            ErrorMessages.NotDispatchable
        );
    }

    [Test]
    public void Permanent_rejection_does_not_retry_and_pending_can_be_cancelled()
    {
        var failed = Pending();
        failed.Begin(1, Now);
        failed.Complete(SubmissionOutcome.PermanentRejection, Now);

        Assert.That(failed.Status, Is.EqualTo(NotificationStatus.Failed));

        var cancelled = Pending();
        cancelled.Cancel(1, Now);

        Assert.That(cancelled.CancelledAt, Is.EqualTo(Now));
        Assert.That(cancelled.NextAttemptAt, Is.Null);
        RuleAssert.Throws<ConflictException>(() => Pending().Begin(2, Now), ErrorMessages.RevisionConflict);
        RuleAssert.Throws<BadRequestException>(
            () => Pending().Begin(1, Now.AddMinutes(-1)),
            ErrorMessages.TimeNotValid
        );
        RuleAssert.Throws<UnprocessableEntityException>(
            () => Pending(scheduledAt: Now.AddHours(1)).Begin(1, Now),
            ErrorMessages.NotDispatchable
        );
    }

    [Test]
    public void Provider_key_is_stable_and_bound_to_school_message_and_attempt()
    {
        var school = Guid.NewGuid();
        var id = Guid.NewGuid();
        var key = Notification.ProviderKey(school, id, 1);

        Assert.That(Notification.ProviderKey(school, id, 1), Is.EqualTo(key));
        Assert.That(Notification.ProviderKey(school, id, 2), Is.Not.EqualTo(key));
        Assert.That(Notification.ProviderKey(Guid.NewGuid(), id, 1), Is.Not.EqualTo(key));
        RuleAssert.Throws<UnprocessableEntityException>(
            () => Notification.ProviderKey(school, id, 4),
            ErrorMessages.AttemptNumberNotValid
        );
    }

    [Test]
    public void A_replacement_for_a_new_address_keeps_the_message_and_gets_a_dispatch_key_of_its_own()
    {
        var original = Pending(scheduledAt: Now.AddHours(1));
        var replacementId = Guid.NewGuid();

        var replacement = original.ReplaceForContact(replacementId, "new@example.test", "contact-2", Now.AddMinutes(5));

        Assert.Multiple(() =>
        {
            Assert.That(replacement.NotificationId, Is.EqualTo(replacementId));
            Assert.That(replacement.RecipientUserId, Is.EqualTo(original.RecipientUserId));
            Assert.That(replacement.Subject, Is.EqualTo(original.Subject));
            Assert.That(replacement.Body, Is.EqualTo(original.Body));
            Assert.That(replacement.DestinationAddress, Is.EqualTo("new@example.test"));
            Assert.That(replacement.ContactRevision, Is.EqualTo("contact-2"));
            Assert.That(replacement.DispatchKey, Is.Not.EqualTo(original.DispatchKey));
            Assert.That(replacement.Status, Is.EqualTo(NotificationStatus.Pending));
            Assert.That(replacement.Revision, Is.EqualTo(1));
            Assert.That(replacement.ScheduledAt, Is.EqualTo(Now.AddHours(1)), "A reminder keeps its time.");
            Assert.That(
                original.Status,
                Is.EqualTo(NotificationStatus.Pending),
                "The original is cancelled by its caller."
            );
        });
    }

    [Test]
    public void A_replacement_of_an_overdue_notification_is_due_at_once()
    {
        var replacement = Pending()
            .ReplaceForContact(Guid.NewGuid(), "new@example.test", "contact-2", Now.AddMinutes(5));

        Assert.That(replacement.ScheduledAt, Is.EqualTo(Now.AddMinutes(5)));
    }

    [Test]
    public void The_dispatch_key_tells_apart_source_revision_kind_and_contact()
    {
        var source = Guid.NewGuid();
        var key = Notification.ComputeDispatchKey(
            "Scheduling",
            source,
            1,
            NotificationType.LessonScheduled,
            "contact-1"
        );

        Assert.Multiple(() =>
        {
            Assert.That(
                Notification.ComputeDispatchKey("Scheduling", source, 1, NotificationType.LessonScheduled, "contact-1"),
                Is.EqualTo(key)
            );
            Assert.That(
                Notification.ComputeDispatchKey("Scheduling", source, 2, NotificationType.LessonScheduled, "contact-1"),
                Is.Not.EqualTo(key)
            );
            Assert.That(
                Notification.ComputeDispatchKey("Scheduling", source, 1, NotificationType.LessonReminder, "contact-1"),
                Is.Not.EqualTo(key)
            );
            Assert.That(
                Notification.ComputeDispatchKey("Scheduling", source, 1, NotificationType.LessonScheduled, "contact-2"),
                Is.Not.EqualTo(key)
            );
            Assert.That(key, Has.Length.EqualTo(64));
        });
    }

    private static Notification Pending(DateTimeOffset? scheduledAt = null)
    {
        var sourceId = Guid.NewGuid();
        return new()
        {
            SchoolId = Guid.NewGuid(),
            NotificationId = Guid.NewGuid(),
            RecipientUserId = Guid.NewGuid(),
            Type = NotificationType.LessonScheduled,
            Subject = "Your lesson was scheduled",
            Body = "Open the application.",
            DestinationAddress = "student@example.test",
            ContactRevision = "contact-1",
            SourceContext = "Scheduling",
            SourceId = sourceId,
            SourceRevision = 1,
            SourceEventId = Guid.NewGuid(),
            DispatchKey = Notification.ComputeDispatchKey(
                "Scheduling",
                sourceId,
                1,
                NotificationType.LessonScheduled,
                "contact-1"
            ),
            ScheduledAt = scheduledAt ?? Now,
            CreatedAt = Now,
            UpdatedAt = Now,
        };
    }

    /// <summary>A notification whose first submission ended without an answer of the provider.</summary>
    private static Notification Unknown()
    {
        var notification = Pending();
        notification.Begin(1, Now);
        notification.Complete(SubmissionOutcome.Unknown, Now);
        return notification;
    }
}
