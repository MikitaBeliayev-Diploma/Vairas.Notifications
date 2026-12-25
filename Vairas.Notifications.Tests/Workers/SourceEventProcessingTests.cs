namespace Vairas.Notifications.Tests.Workers;

/// <summary>
/// The messages of Scheduling and Learning Tracking, handled as the inbox worker handles them: against the real
/// database, with the owners of the facts answering over HTTP.
/// </summary>
[TestFixture, Category("Integration"), NonParallelizable]
public sealed class SourceEventProcessingTests : SourceEventTestBase
{
    [Test]
    public async Task Event_replay_semantic_duplicates_and_concurrent_consumption_create_only_one_notice_and_reminder()
    {
        var message = LessonEvent();
        await Task.WhenAll(ConsumeAsync(message), ConsumeAsync(message));
        await ConsumeAsync(message with { EventId = Guid.NewGuid() });
        var rows = await NotificationsAsync();
        Assert.That(rows, Has.Length.EqualTo(2));
        Assert.That(
            rows.Select(x => x.Type),
            Is.EquivalentTo(new[] { NotificationType.LessonScheduled, NotificationType.LessonReminder })
        );
        Assert.That(rows.All(x => x.Body.Contains("https://vairas.test/", StringComparison.Ordinal)), Is.True);
        Assert.That(
            rows.Single(x => x.Type == NotificationType.LessonReminder).ScheduledAt,
            Is.EqualTo(Fact.StartsAt!.Value.AddDays(-1)).Within(TimeSpan.FromMilliseconds(1))
        );
        var reused = message with { CorrelationId = "changed-envelope" };
        Assert.That(
            Assert.ThrowsAsync<ConflictException>(async () => await ConsumeAsync(reused))!.Message,
            Is.EqualTo(ErrorMessages.EventIdReused)
        );
    }

    [Test]
    public async Task Reschedule_invalidates_old_pending_and_cancellation_invalidates_the_replacement_reminder()
    {
        await ConsumeAsync(LessonEvent());
        Fact = Fact with
        {
            Revision = 2,
            StartsAt = Fact.StartsAt!.Value.AddDays(1),
            EndsAt = Fact.EndsAt!.Value.AddDays(1),
        };
        await ConsumeAsync(LessonEvent(SourceEvents.LessonRescheduled));
        var after = await NotificationsAsync();
        Assert.That(after.Count(x => x.Status == NotificationStatus.Cancelled), Is.EqualTo(2));
        Assert.That(after.Count(x => x.Status == NotificationStatus.Pending), Is.EqualTo(2));
        Fact = Fact with { Revision = 3, Status = SourceStatuses.Cancelled };
        await ConsumeAsync(LessonEvent(SourceEvents.LessonCancelled));
        var cancelled = await NotificationsAsync();
        Assert.That(cancelled.Count(x => x.Status == NotificationStatus.Cancelled), Is.EqualTo(4));
        Assert.That(
            cancelled.Single(x => x.Status == NotificationStatus.Pending).Type,
            Is.EqualTo(NotificationType.LessonCancelled)
        );
        await ConsumeAsync(LessonEvent(SourceEvents.LessonCancelled));
        Assert.That(
            (await NotificationsAsync()).Count(x => x.Status == NotificationStatus.Pending),
            Is.EqualTo(1),
            "A semantic duplicate must not cancel the current cancellation notice."
        );
    }

    [Test]
    public async Task Outage_has_no_receipt_and_unverified_email_is_not_used()
    {
        var message = LessonEvent();
        Env.Dependencies.Available = false;
        Assert.ThrowsAsync<ServiceUnavailableException>(async () => await ConsumeAsync(message));
        Assert.That(await InboxReceiptAsync(message), Is.Null);
        Assert.That(await NotificationsAsync(), Is.Empty);
        Env.Dependencies.Available = true;
        Env.Dependencies.EmailEligible = false;
        Env.Dependencies.Email = null;
        await ConsumeAsync(message);
        Assert.That(await NotificationsAsync(), Is.Empty);
        Assert.That((await InboxReceiptAsync(message))!.Outcome, Is.EqualTo(InboxOutcome.Applied));
    }

    [Test]
    public async Task Assessment_correction_cancels_obsolete_notice_and_annulment_creates_no_new_notice()
    {
        var enrollment = Guid.NewGuid();
        Fact = new(
            Env.School,
            Source,
            1,
            SourceKinds.Assessment,
            SourceStatuses.Recorded,
            null,
            null,
            [enrollment],
            null,
            DateTimeOffset.UtcNow,
            AssessmentOutcomes.Passed
        );
        await ConsumeAsync(AssessmentEvent(SourceEvents.AssessmentPassed, enrollment));
        Assert.That((await NotificationsAsync()).Single().Type, Is.EqualTo(NotificationType.AssessmentPassed));
        Fact = Fact with { Revision = 2, Outcome = AssessmentOutcomes.Failed };
        await ConsumeAsync(AssessmentEvent(SourceEvents.AssessmentResultRevised, enrollment));
        Assert.That(
            (await NotificationsAsync()).Single(x => x.Status == NotificationStatus.Pending).Type,
            Is.EqualTo(NotificationType.AssessmentFailed)
        );
        Fact = Fact with { Revision = 3, Status = SourceStatuses.Annulled };
        await ConsumeAsync(AssessmentEvent(SourceEvents.AssessmentResultRevised, enrollment));
        Assert.That((await NotificationsAsync()).All(x => x.Status == NotificationStatus.Cancelled), Is.True);
    }

    /// <summary>A message of Learning Tracking about the assessment as it is now.</summary>
    private SourceMessage AssessmentEvent(string type, Guid enrollment)
    {
        var payload =
            type == SourceEvents.AssessmentResultRevised
                ? JsonSerializer.Serialize(
                    new
                    {
                        schoolId = Env.School,
                        assessmentId = Source,
                        enrollmentId = enrollment,
                        version = Fact.Revision,
                        status = Fact.Status,
                    },
                    Json
                )
                : JsonSerializer.Serialize(
                    new
                    {
                        schoolId = Env.School,
                        assessmentId = Source,
                        enrollmentId = enrollment,
                        assessedAt = Fact.AssessedAt,
                    },
                    Json
                );
        return new(
            Guid.NewGuid(),
            type,
            1,
            SourceProducers.Learning,
            Env.School,
            Source,
            Fact.Revision,
            DateTimeOffset.UtcNow,
            "assessment-fixture",
            payload
        );
    }
}
