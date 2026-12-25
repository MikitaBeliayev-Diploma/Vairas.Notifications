namespace Vairas.Notifications.Business.Tests.Services;

[TestFixture, Category("Unit")]
public sealed class NotificationServiceTests : BusinessTestBase
{
    [Test]
    public async Task A_recipient_reads_the_status_of_their_own_notification_only()
    {
        var own = AddNotification(Guid.NewGuid());
        var foreign = AddNotification(Guid.NewGuid(), recipientUserId: Guid.NewGuid());
        var recipient = new NotificationActor(School, Student, false, Start.AddSeconds(20), "verified");

        var status = await StatusService.GetStatusAsync(School, own.NotificationId, recipient, default);

        Assert.Multiple(() =>
        {
            Assert.That(
                status,
                Is.EqualTo(new NotificationStatusDto(own.NotificationId, NotificationStatus.Pending, 1))
            );
            Assert.ThrowsAsync<NotFoundException>(
                async () => await StatusService.GetStatusAsync(School, foreign.NotificationId, recipient, default),
                "A notification of somebody else looks as if it did not exist."
            );
            Assert.That(Transactions.All(x => !x.Write), Is.True);
        });
    }

    [Test]
    public async Task An_administrator_reads_every_status_and_lists_the_newest_notifications_first()
    {
        var older = AddNotification(Guid.NewGuid(), recipientUserId: Guid.NewGuid());
        var newer = AddNotification(Guid.NewGuid(), NotificationStatus.Sent);
        NotificationRows.Remove(newer);
        NotificationRows.Add(Recreated(newer, Start.AddMinutes(1)));

        var status = await StatusService.GetStatusAsync(School, older.NotificationId, Administrator, default);
        var list = await StatusService.ListNotificationsAsync(School, 50, null, Administrator, default);
        var page = await StatusService.ListNotificationsAsync(School, 50, Start.AddMinutes(1), Administrator, default);

        Assert.Multiple(() =>
        {
            Assert.That(status.NotificationId, Is.EqualTo(older.NotificationId));
            Assert.That(
                list.Select(x => x.NotificationId),
                Is.EqualTo(new[] { newer.NotificationId, older.NotificationId })
            );
            Assert.That(list[0].Status, Is.EqualTo(NotificationStatus.Sent));
            Assert.That(page.Select(x => x.NotificationId), Is.EqualTo(new[] { older.NotificationId }));
        });
    }

    [TestCase(0)]
    [TestCase(101)]
    public void A_list_is_asked_for_between_one_and_a_hundred_notifications(int limit)
    {
        Assert.ThrowsAsync<BadRequestException>(async () =>
            await StatusService.ListNotificationsAsync(School, limit, null, Administrator, default)
        );
        Assert.That(Transactions, Is.Empty);
    }

    [Test]
    public void Only_an_administrator_lists_notifications_and_only_a_member_reads_a_status()
    {
        var recipient = new NotificationActor(School, Student, false, Start.AddSeconds(20), "verified");
        var stranger = new NotificationActor(Guid.NewGuid(), Student, false, Start.AddSeconds(20), "verified");

        Assert.Multiple(() =>
        {
            Assert.ThrowsAsync<ForbiddenException>(async () =>
                await StatusService.ListNotificationsAsync(School, 50, null, recipient, default)
            );
            Assert.ThrowsAsync<ForbiddenException>(async () =>
                await StatusService.GetStatusAsync(School, Guid.NewGuid(), stranger, default)
            );
            Assert.ThrowsAsync<BadRequestException>(async () =>
                await StatusService.GetStatusAsync(School, Guid.Empty, recipient, default)
            );
            Assert.That(Transactions, Is.Empty);
        });
    }

    [Test]
    public async Task A_pending_notification_is_cancelled_once_and_the_repetition_returns_the_saved_answer()
    {
        var notification = AddNotification(Guid.NewGuid());
        var command = Cancel(notification.NotificationId, 1);

        var answer = await StatusService.CancelNotificationAsync(command, Administrator, default);
        var repeated = await StatusService.CancelNotificationAsync(command, Administrator, default);

        Assert.Multiple(() =>
        {
            Assert.That(answer.Replayed, Is.False);
            Assert.That(answer.Resource.Status, Is.EqualTo(NotificationStatus.Cancelled));
            Assert.That(answer.Resource.Revision, Is.EqualTo(2));
            Assert.That(notification.CancelledAt, Is.EqualTo(Start));
            Assert.That(repeated.Replayed, Is.True);
            Assert.That(repeated.Resource, Is.EqualTo(answer.Resource));
            Assert.That(ReceiptRows.Single().CommandName, Is.EqualTo(CommandNames.CancelPendingNotification));
            Assert.That(ReceiptRows.Single().ResultingRevision, Is.EqualTo(2));
            Assert.That(Commits, Is.EqualTo(1));
        });
    }

    [TestCase(NotificationStatus.Sending)]
    [TestCase(NotificationStatus.DeliveryUnknown)]
    [TestCase(NotificationStatus.Sent)]
    public void A_notification_that_left_the_queue_cannot_be_cancelled(NotificationStatus status)
    {
        var notification = AddNotification(Guid.NewGuid(), status);

        AssertRule<ConflictException>(
            async () =>
                await StatusService.CancelNotificationAsync(
                    Cancel(notification.NotificationId, 1),
                    Administrator,
                    default
                ),
            ErrorMessages.CancellationTooLate
        );
        Assert.That(ReceiptRows, Is.Empty);
        Assert.That(Commits, Is.Zero);
    }

    [Test]
    public void A_cancellation_needs_the_current_revision_and_an_existing_notification()
    {
        var notification = AddNotification(Guid.NewGuid());

        AssertRule<ConflictException>(
            async () =>
                await StatusService.CancelNotificationAsync(
                    Cancel(notification.NotificationId, 4),
                    Administrator,
                    default
                ),
            ErrorMessages.RevisionConflict
        );
        Assert.ThrowsAsync<NotFoundException>(async () =>
            await StatusService.CancelNotificationAsync(Cancel(Guid.NewGuid(), 1), Administrator, default)
        );
        Assert.That(notification.Status, Is.EqualTo(NotificationStatus.Pending));
    }

    private CancelNotificationCommand Cancel(Guid notificationId, long expectedRevision)
    {
        return new()
        {
            SchoolId = School,
            NotificationId = notificationId,
            OperationId = Guid.NewGuid(),
            ExpectedRevision = expectedRevision,
        };
    }

    /// <summary>The same notification as if it had been prepared at another moment.</summary>
    private static Notification Recreated(Notification notification, DateTimeOffset createdAt)
    {
        return new()
        {
            SchoolId = notification.SchoolId,
            NotificationId = notification.NotificationId,
            RecipientUserId = notification.RecipientUserId,
            Type = notification.Type,
            SourceId = notification.SourceId,
            SourceEventId = notification.SourceEventId,
            Status = notification.Status,
            AttemptCount = notification.AttemptCount,
            ScheduledAt = notification.ScheduledAt,
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
        };
    }
}
