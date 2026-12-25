namespace Vairas.Notifications.Domain.Tests.Entities;

[TestFixture, Category("Unit")]
public sealed class NotificationTemplateTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void Template_has_no_delivery_channel_and_preserves_identity_when_updated()
    {
        var schoolId = Guid.NewGuid();
        var templateId = Guid.NewGuid();
        var template = NotificationTemplate.Create(
            schoolId,
            templateId,
            NotificationType.LessonScheduled,
            "Lesson at {{startsAt}}",
            "{{schoolName}} {{appLink}}",
            Now
        );

        template.Update("New subject", "New body", 1, Now.AddSeconds(1));

        Assert.Multiple(() =>
        {
            Assert.That(template.TemplateId, Is.EqualTo(templateId));
            Assert.That(template.SchoolId, Is.EqualTo(schoolId));
            Assert.That(template.Revision, Is.EqualTo(2));
            Assert.That(template.SubjectTemplate, Is.EqualTo("New subject"));
            Assert.That(typeof(NotificationTemplate).GetProperty("Channel"), Is.Null);
        });
    }

    [Test]
    public void Archive_is_terminal_and_revision_is_required()
    {
        var template = Active();
        RuleAssert.Throws<ConflictException>(() => template.Update("a", "b", 2, Now), ErrorMessages.RevisionConflict);

        template.Archive(1, Now);

        Assert.That(template.Status, Is.EqualTo(TemplateStatus.Archived));
        RuleAssert.Throws<ConflictException>(() => template.Update("a", "b", 2, Now), ErrorMessages.TemplateArchived);
        RuleAssert.Throws<ConflictException>(() => template.Archive(2, Now), ErrorMessages.TemplateArchived);
        RuleAssert.Throws<BadRequestException>(
            () => Active().Archive(1, Now.AddSeconds(-1)),
            ErrorMessages.TimeNotValid
        );
    }

    [Test]
    public void A_recipient_gets_the_text_of_their_own_audience_before_the_common_one()
    {
        var common = Active(TemplateAudiences.All);
        var forTeachers = Active(TemplateAudiences.Teacher);
        var archived = Active(TemplateAudiences.Student);
        archived.Archive(1, Now);
        var otherEvent = NotificationTemplate.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            NotificationType.LessonCancelled,
            "Cancelled",
            "Open {{appLink}}",
            Now,
            TemplateAudiences.Student
        );
        NotificationTemplate[] templates = [common, forTeachers, archived, otherEvent];

        Assert.Multiple(() =>
        {
            Assert.That(
                NotificationTemplate.For(templates, NotificationType.AssessmentPassed, teacher: true),
                Is.SameAs(forTeachers)
            );
            Assert.That(
                NotificationTemplate.For(templates, NotificationType.AssessmentPassed, teacher: false),
                Is.SameAs(common)
            );
            Assert.That(
                NotificationTemplate.For(templates, NotificationType.AssessmentFailed, teacher: false),
                Is.Null
            );
        });
    }

    [Test]
    public void A_template_cannot_be_created_for_an_unknown_audience_or_without_identifiers()
    {
        Assert.Multiple(() =>
        {
            RuleAssert.Throws<BadRequestException>(() => Create(audience: "Parents"), ErrorMessages.RequestNotValid);
            RuleAssert.Throws<BadRequestException>(() => Create(templateId: Guid.Empty), ErrorMessages.RequestNotValid);
            RuleAssert.Throws<BadRequestException>(
                () => Create(type: (NotificationType)999),
                ErrorMessages.RequestNotValid
            );
        });
    }

    private static NotificationTemplate Active(string audience = TemplateAudiences.All)
    {
        return Create(audience: audience);
    }

    private static NotificationTemplate Create(
        Guid? templateId = null,
        NotificationType type = NotificationType.AssessmentPassed,
        string audience = TemplateAudiences.All
    )
    {
        return NotificationTemplate.Create(
            Guid.NewGuid(),
            templateId ?? Guid.NewGuid(),
            type,
            "Result",
            "Open {{appLink}}",
            Now,
            audience
        );
    }
}
