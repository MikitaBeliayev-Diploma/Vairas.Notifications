namespace Vairas.Notifications.Tests.Infrastructure;

/// <summary>
/// Tests of the background work start from a practical lesson in two days that Scheduling knows, with one recipient
/// whom School Management names and whose address Authentication has confirmed.
/// </summary>
public abstract class SourceEventTestBase : IntegrationTestBase
{
    /// <summary>The lesson or the assessment the tests are about.</summary>
    protected Guid Source { get; private set; }

    /// <summary>The user who is told about the source.</summary>
    protected Guid Recipient { get; private set; }

    /// <summary>What the owner of the source says about it now; a test changes it to describe another state.</summary>
    protected SourceFact Fact
    {
        get { return Env.Dependencies.Source!; }
        set { Env.Dependencies.Source = value; }
    }

    [SetUp]
    public void PrepareLesson()
    {
        Source = Guid.NewGuid();
        Recipient = Guid.NewGuid();
        Fact = new(
            Env.School,
            Source,
            1,
            SourceKinds.Lesson,
            SourceStatuses.Scheduled,
            DateTimeOffset.UtcNow.AddDays(2),
            DateTimeOffset.UtcNow.AddDays(2).AddHours(1),
            [Guid.NewGuid()],
            Guid.NewGuid(),
            null,
            null
        );
        Env.Dependencies.Recipients = [Recipient];
    }

    /// <summary>
    /// A message of Scheduling about the lesson as it is now. Every call makes a new event unless
    /// <paramref name="id"/> is given.
    /// </summary>
    protected SourceMessage LessonEvent(string type = SourceEvents.LessonScheduled, Guid? id = null)
    {
        var payload =
            type == SourceEvents.LessonCancelled
                ? JsonSerializer.Serialize(
                    new
                    {
                        schoolId = Env.School,
                        lessonId = Source,
                        lessonKind = LessonKinds.Practical,
                        teacherId = Fact.TeacherId,
                        enrollmentId = Fact.EnrollmentIds[0],
                        vehicleId = Source,
                        cancelledAt = DateTimeOffset.UtcNow,
                    },
                    Json
                )
                : JsonSerializer.Serialize(
                    new
                    {
                        schoolId = Env.School,
                        lessonId = Source,
                        lessonKind = LessonKinds.Practical,
                        teacherId = Fact.TeacherId,
                        enrollmentId = Fact.EnrollmentIds[0],
                        vehicleId = Source,
                        startsAt = Fact.StartsAt,
                        endsAt = Fact.EndsAt,
                        previousStartsAt = Fact.StartsAt!.Value.AddHours(-1),
                        previousEndsAt = Fact.EndsAt!.Value.AddHours(-1),
                    },
                    Json
                );
        return new(
            id ?? Guid.NewGuid(),
            type,
            1,
            SourceProducers.Scheduling,
            Env.School,
            Source,
            Fact.Revision,
            DateTimeOffset.UtcNow,
            "delivery-fixture",
            payload
        );
    }

    /// <summary>Handles the "lesson scheduled" message and returns the notice that is due at once.</summary>
    protected async Task<Notification> PreparedNoticeAsync()
    {
        await ConsumeAsync(LessonEvent());
        return (await NotificationsAsync()).Single(x => x.Type == NotificationType.LessonScheduled);
    }
}
