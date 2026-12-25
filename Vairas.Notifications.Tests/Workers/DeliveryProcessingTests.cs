namespace Vairas.Notifications.Tests.Workers;

/// <summary>
/// The delivery of prepared notifications, run step by step as the delivery worker runs it: against the real
/// database, with the owners of the facts answering over HTTP and a mail provider the test controls.
/// </summary>
[TestFixture, Category("Integration"), NonParallelizable]
public sealed class DeliveryProcessingTests : SourceEventTestBase
{
    [Test]
    public async Task Unknown_provider_outcome_reconciles_positive_evidence_without_second_submission()
    {
        var notice = await PreparedNoticeAsync();
        Env.SubmissionAnswer = new(SubmissionOutcome.Unknown, ErrorCode: "ACK_LOST");
        await ProcessAsync(notice.NotificationId);
        Assert.That(
            (await NotificationAsync(notice.NotificationId)).Status,
            Is.EqualTo(NotificationStatus.DeliveryUnknown)
        );
        await ProcessAsync(notice.NotificationId);
        Assert.That(Env.Submissions, Is.EqualTo(1));
        Env.ReconciliationAnswer = new(SubmissionOutcome.Accepted, "gmail-message-id");
        await ProcessAsync(notice.NotificationId);
        Assert.That((await NotificationAsync(notice.NotificationId)).Status, Is.EqualTo(NotificationStatus.Sent));
        Assert.That((await LatestAttemptAsync(notice.NotificationId))!.Status, Is.EqualTo(AttemptStatus.Accepted));
        Assert.That(Env.Submissions, Is.EqualTo(1));
    }

    [Test]
    public async Task Multiple_workers_claim_one_submission_and_finished_attempt_is_immutable()
    {
        var notice = await PreparedNoticeAsync();
        await Task.WhenAll(
            ProcessAsync(notice.NotificationId),
            ProcessAsync(notice.NotificationId),
            ProcessAsync(notice.NotificationId)
        );
        var sent = await NotificationAsync(notice.NotificationId);
        Assert.That(sent.Status, Is.EqualTo(NotificationStatus.Sent));
        Assert.That(sent.AttemptCount, Is.EqualTo(1));
        Assert.That(Env.Submissions, Is.EqualTo(1));
        var attempt = (await LatestAttemptAsync(notice.NotificationId))!;
        var error = Assert.ThrowsAsync<PostgresException>(async () =>
            await TestDatabase.ExecuteAsync(
                Env.Database.OwnerConnection,
                $"UPDATE notifications.notification_delivery_attempt SET status='Rejected' WHERE attempt_id='{attempt.AttemptId}'"
            )
        );
        Assert.That(error!.SqlState, Is.EqualTo("P0001"));
    }

    [Test]
    public async Task Worker_crash_after_claim_recovers_to_unknown_instead_of_resending()
    {
        var notice = await PreparedNoticeAsync();
        // The state a worker leaves behind when it disappears between the claim and the answer of the provider.
        await using (var db = Env.Database.OwnerDb())
        {
            var now = await db
                .Database.SqlQueryRaw<DateTimeOffset>("SELECT clock_timestamp() AS \"Value\"")
                .SingleAsync();
            var claimed = await db.Notifications.SingleAsync(x => x.NotificationId == notice.NotificationId);
            claimed.Begin(claimed.Revision, now);
            db.DeliveryAttempts.Add(
                new()
                {
                    SchoolId = Env.School,
                    AttemptId = Guid.NewGuid(),
                    NotificationId = notice.NotificationId,
                    Number = 1,
                    ProviderKey = Notification.ProviderKey(Env.School, notice.NotificationId, 1),
                    Status = AttemptStatus.Started,
                    StartedAt = now,
                }
            );
            await db.SaveChangesAsync();
        }

        // The test shortens the recovery threshold without rewriting immutable attempt timestamps.
        Env.Delivery.SendingTimeoutSeconds = 0;
        await ProcessAsync(notice.NotificationId);
        Assert.That(
            (await NotificationAsync(notice.NotificationId)).Status,
            Is.EqualTo(NotificationStatus.DeliveryUnknown)
        );
        Assert.That(Env.Submissions, Is.Zero);
    }

    [Test]
    public async Task Changed_contact_cancels_snapshot_and_creates_a_new_authorized_intent_before_submission()
    {
        var old = await PreparedNoticeAsync();
        Env.Dependencies.EmailRevision = new('2', 64);
        Env.Dependencies.Email = "changed@example.test";
        await ProcessAsync(old.NotificationId);
        var rows = await NotificationsAsync();
        Assert.That(
            rows.Single(x => x.NotificationId == old.NotificationId).Status,
            Is.EqualTo(NotificationStatus.Cancelled)
        );
        var replacement = rows.Single(x =>
            x.Type == NotificationType.LessonScheduled && x.Status == NotificationStatus.Pending
        );
        Assert.That(replacement.DestinationAddress, Is.EqualTo("changed@example.test"));
        Assert.That(Env.Submissions, Is.Zero);
        await ProcessAsync(replacement.NotificationId);
        Assert.That(Env.Submissions, Is.EqualTo(1));
    }

    [Test]
    public async Task Recipient_revocation_source_change_and_contact_outage_never_submit()
    {
        var notice = await PreparedNoticeAsync();
        Env.Dependencies.Available = false;
        Assert.ThrowsAsync<ServiceUnavailableException>(async () => await ProcessAsync(notice.NotificationId));
        Assert.That((await NotificationAsync(notice.NotificationId)).Status, Is.EqualTo(NotificationStatus.Pending));
        Env.Dependencies.Available = true;
        Env.Dependencies.Recipients = [];
        await ProcessAsync(notice.NotificationId);
        Assert.That(Env.Submissions, Is.Zero);
        Assert.That((await NotificationAsync(notice.NotificationId)).Status, Is.EqualTo(NotificationStatus.Cancelled));
    }

    [Test]
    public async Task Definitive_rejection_persists_retry_and_future_reminder_is_not_submitted_early()
    {
        await ConsumeAsync(LessonEvent());
        var rows = await NotificationsAsync();
        var reminder = rows.Single(x => x.Type == NotificationType.LessonReminder);
        await ProcessAsync(reminder.NotificationId);
        Assert.That(Env.Submissions, Is.Zero);
        Env.SubmissionAnswer = new(SubmissionOutcome.RetryableRejection, ErrorCode: "QUOTA_REJECTED");
        var immediate = rows.Single(x => x.Type == NotificationType.LessonScheduled);
        await ProcessAsync(immediate.NotificationId);
        var pending = await NotificationAsync(immediate.NotificationId);
        Assert.That(pending.Status, Is.EqualTo(NotificationStatus.Pending));
        Assert.That((await LatestAttemptAsync(immediate.NotificationId))!.Status, Is.EqualTo(AttemptStatus.Rejected));
        Assert.That(pending.NextAttemptAt, Is.GreaterThan(DateTimeOffset.UtcNow.AddSeconds(30)));
        await ProcessAsync(immediate.NotificationId);
        Assert.That(Env.Submissions, Is.EqualTo(1));
    }

    [Test]
    public async Task Provider_call_is_bounded_by_the_current_admission_and_timeout_never_blindly_retries()
    {
        var notice = await PreparedNoticeAsync();
        Env.Dependencies.EvidenceSeconds = 3;
        Env.ProviderNeverAnswers = true;
        await ProcessAsync(notice.NotificationId);
        Assert.That(
            (await NotificationAsync(notice.NotificationId)).Status,
            Is.EqualTo(NotificationStatus.DeliveryUnknown)
        );
        Assert.That(Env.Submissions, Is.EqualTo(1));
        await ProcessAsync(notice.NotificationId);
        Assert.That(Env.Submissions, Is.EqualTo(1));
    }
}
