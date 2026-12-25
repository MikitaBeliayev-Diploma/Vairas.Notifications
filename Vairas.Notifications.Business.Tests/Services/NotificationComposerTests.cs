namespace Vairas.Notifications.Business.Tests.Services;

[TestFixture, Category("Unit")]
public sealed class NotificationComposerTests : BusinessTestBase
{
    [Test]
    public void Without_a_template_of_the_school_the_built_in_text_is_used()
    {
        var sourceId = Guid.NewGuid();
        var message = LessonMessage(sourceId);

        var notification = Compose(message, LessonFact(sourceId), Student, NotificationType.LessonScheduled)!;

        Assert.Multiple(() =>
        {
            Assert.That(notification.Subject, Is.EqualTo("Your lesson was scheduled"));
            Assert.That(
                notification.Body,
                Is.EqualTo(
                    $"{SchoolName}: open the Vairas application for details: {ApplicationOrigin}/schools/{School:D}/lessons/{sourceId:D}"
                )
            );
            Assert.That(notification.TemplateId, Is.Null);
            Assert.That(notification.TemplateRevision, Is.Null);
            Assert.That(notification.SchoolId, Is.EqualTo(School));
            Assert.That(notification.RecipientUserId, Is.EqualTo(Student));
            Assert.That(notification.DestinationAddress, Is.EqualTo(Address));
            Assert.That(notification.ContactRevision, Is.EqualTo(ContactRevision));
            Assert.That(notification.SourceContext, Is.EqualTo(SourceContexts.Scheduling));
            Assert.That(notification.SourceEventId, Is.EqualTo(message.EventId));
            Assert.That(notification.CorrelationId, Is.EqualTo(Correlation));
            Assert.That(notification.ScheduledAt, Is.EqualTo(Start), "A notice is due at once.");
            Assert.That(notification.Status, Is.EqualTo(NotificationStatus.Pending));
            Assert.That(
                notification.DispatchKey,
                Is.EqualTo(
                    Notification.ComputeDispatchKey(
                        SourceContexts.Scheduling,
                        sourceId,
                        1,
                        NotificationType.LessonScheduled,
                        ContactRevision
                    )
                )
            );
        });
    }

    [Test]
    public void A_teacher_gets_the_text_written_for_teachers_and_a_student_the_common_one()
    {
        var sourceId = Guid.NewGuid();
        var common = Template("For everybody at {{startsAt}}", TemplateAudiences.All);
        var forTeachers = Template("For the teacher until {{endsAt}}", TemplateAudiences.Teacher);
        forTeachers.Update("For the teacher until {{endsAt}}", "{{schoolName}}", 1, Start);
        NotificationTemplate[] templates = [common, forTeachers];

        var toTeacher = Compose(
            LessonMessage(sourceId),
            LessonFact(sourceId),
            Teacher,
            NotificationType.LessonScheduled,
            templates
        )!;
        var toStudent = Compose(
            LessonMessage(sourceId),
            LessonFact(sourceId),
            Student,
            NotificationType.LessonScheduled,
            templates
        )!;

        Assert.Multiple(() =>
        {
            Assert.That(toTeacher.Subject, Is.EqualTo("For the teacher until 2026-11-26T13:30:00.0000000+00:00"));
            Assert.That(toTeacher.Body, Is.EqualTo(SchoolName));
            Assert.That(toTeacher.TemplateId, Is.EqualTo(forTeachers.TemplateId));
            Assert.That(toTeacher.TemplateRevision, Is.EqualTo(2));
            Assert.That(toStudent.Subject, Is.EqualTo("For everybody at 2026-11-26T12:00:00.0000000+00:00"));
            Assert.That(toStudent.TemplateId, Is.EqualTo(common.TemplateId));
        });
    }

    [Test]
    public void A_reminder_is_due_the_configured_time_before_the_lesson()
    {
        var sourceId = Guid.NewGuid();
        DeliverySettings.ReminderMinutes = 60;

        var reminder = Compose(
            LessonMessage(sourceId),
            LessonFact(sourceId),
            Student,
            NotificationType.LessonReminder,
            reminder: true
        )!;

        Assert.Multiple(() =>
        {
            Assert.That(reminder.ScheduledAt, Is.EqualTo(Start.AddDays(2).AddMinutes(-60)));
            Assert.That(reminder.Subject, Is.EqualTo("Your upcoming lesson"));
            Assert.That(reminder.Type, Is.EqualTo(NotificationType.LessonReminder));
        });
    }

    [Test]
    public void Nothing_is_prepared_for_a_lesson_that_is_over_or_a_reminder_that_is_already_due()
    {
        var sourceId = Guid.NewGuid();
        DeliverySettings.ReminderMinutes = 3 * 24 * 60;

        var lateReminder = Compose(
            LessonMessage(sourceId),
            LessonFact(sourceId),
            Student,
            NotificationType.LessonReminder,
            reminder: true
        );
        Clock.Advance(TimeSpan.FromDays(3));
        var afterLesson = Compose(
            LessonMessage(sourceId),
            LessonFact(sourceId),
            Student,
            NotificationType.LessonScheduled
        );

        Assert.Multiple(() =>
        {
            Assert.That(lateReminder, Is.Null);
            Assert.That(afterLesson, Is.Null);
        });
    }

    [Test]
    public void A_result_of_an_assessment_links_to_the_assessment()
    {
        var sourceId = Guid.NewGuid();

        var notification = Compose(
            AssessmentMessage(sourceId),
            AssessmentFact(sourceId),
            Student,
            NotificationType.AssessmentPassed
        )!;

        Assert.Multiple(() =>
        {
            Assert.That(notification.Subject, Is.EqualTo("An assessment result is available"));
            Assert.That(notification.Body, Does.EndWith($"/schools/{School:D}/assessments/{sourceId:D}"));
            Assert.That(notification.SourceContext, Is.EqualTo(SourceContexts.LearningTracking));
        });
    }

    [TestCase(NotificationType.LessonRescheduled, "Your lesson time changed")]
    [TestCase(NotificationType.LessonCancelled, "Your lesson was cancelled")]
    public void Every_kind_of_lesson_notice_has_a_built_in_subject(NotificationType type, string subject)
    {
        var sourceId = Guid.NewGuid();

        var notification = Compose(LessonMessage(sourceId), LessonFact(sourceId), Student, type)!;

        Assert.That(notification.Subject, Is.EqualTo(subject));
    }

    [Test]
    public void A_text_that_cannot_be_rendered_is_a_fault_to_retry_and_not_a_wrong_message()
    {
        var sourceId = Guid.NewGuid();
        var scope = Scope(Student) with { SchoolName = "Two\nlines" };

        var error = Assert.Throws<InvalidOperationException>(() =>
            Composer.Compose(
                LessonMessage(sourceId),
                LessonFact(sourceId),
                scope,
                Contact(Student),
                NotificationType.LessonScheduled,
                [],
                Clock.GetUtcNow(),
                reminder: false
            )
        );

        Assert.That(error!.InnerException, Is.InstanceOf<UnprocessableEntityException>());
    }

    private Notification? Compose(
        SourceMessage message,
        SourceFact source,
        Guid recipientUserId,
        NotificationType type,
        IReadOnlyList<NotificationTemplate>? templates = null,
        bool reminder = false
    )
    {
        return Composer.Compose(
            message,
            source,
            Scope(Student, Teacher),
            Contact(recipientUserId),
            type,
            templates ?? [],
            Clock.GetUtcNow(),
            reminder
        );
    }

    private NotificationTemplate Template(string subject, string audience)
    {
        return NotificationTemplate.Create(
            School,
            Guid.NewGuid(),
            NotificationType.LessonScheduled,
            subject,
            "{{schoolName}}",
            Start,
            audience
        );
    }
}
