namespace Vairas.Notifications.Business.Tests.Services;

/// <summary>
/// The fingerprint of a request is stored with its receipt. A receipt written before an upgrade must still be
/// recognised after it, so the values here are fixed: they were computed outside the service from the canonical
/// text <c>{"command":…,"target":…,"request":{…}}</c>.
/// </summary>
[TestFixture, Category("Unit")]
public sealed class CommandFingerprintTests
{
    private static readonly Guid Target = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid School = Guid.Parse("22222222-2222-2222-2222-222222222222");

    [Test]
    public void The_fingerprint_of_a_created_template_covers_its_kind_text_and_audience()
    {
        var command = new CreateTemplateCommand
        {
            SchoolId = School,
            OperationId = Target,
            Type = NotificationType.LessonScheduled,
            SubjectTemplate = "Subject",
            BodyTemplate = "Body",
        };

        Assert.Multiple(() =>
        {
            Assert.That(
                CommandFingerprint.Compute(command),
                Is.EqualTo("df9b4748e4622733b4531c2e7cfdcbfba77db68377b0c9d062f87e7f8008d215")
            );
            Assert.That(
                CommandFingerprint.Compute(command with { Audience = TemplateAudiences.Teacher }),
                Is.EqualTo("f108d328c218ae14fec73e368879481038937dcba7d25835602bfc2ff6a9ee3a")
            );
        });
    }

    [Test]
    public void The_fingerprints_of_changes_cover_the_target_and_the_expected_revision()
    {
        var update = new UpdateTemplateCommand
        {
            SchoolId = School,
            TemplateId = Target,
            OperationId = Guid.NewGuid(),
            SubjectTemplate = "Subject",
            BodyTemplate = "Body",
            ExpectedRevision = 3,
        };
        var archive = new ArchiveTemplateCommand
        {
            SchoolId = School,
            TemplateId = Target,
            OperationId = Guid.NewGuid(),
            ExpectedRevision = 3,
        };
        var cancel = new CancelNotificationCommand
        {
            SchoolId = School,
            NotificationId = Target,
            OperationId = Guid.NewGuid(),
            ExpectedRevision = 3,
        };

        Assert.Multiple(() =>
        {
            Assert.That(
                CommandFingerprint.Compute(update),
                Is.EqualTo("299f47c85641314741c2ea2e9426995f84f035b0d93790596102dfbbffd708fa")
            );
            Assert.That(
                CommandFingerprint.Compute(archive),
                Is.EqualTo("ee167f93413e4f3e62049d7e535897d4986112d2f05a591c60448d0a230a1546")
            );
            Assert.That(
                CommandFingerprint.Compute(cancel),
                Is.EqualTo("942979b013d6274425a92dd3cc9b9eabc6a7206233f95e261d549aeacf19ea30")
            );
            Assert.That(
                CommandFingerprint.Compute(archive with { ExpectedRevision = 4 }),
                Is.Not.EqualTo(CommandFingerprint.Compute(archive))
            );
            Assert.That(
                CommandFingerprint.Compute(archive with { OperationId = Guid.NewGuid(), SchoolId = Guid.NewGuid() }),
                Is.EqualTo(CommandFingerprint.Compute(archive)),
                "The operation and the school are checked apart from the fingerprint."
            );
        });
    }
}
