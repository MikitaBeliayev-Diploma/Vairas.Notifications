namespace Vairas.Notifications.Domain.Tests.Entities;

[TestFixture, Category("Unit")]
public sealed class NotificationRendererTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    [TestCase("", "Body")]
    [TestCase("Subject", " ")]
    [TestCase("Subject\r\nBcc:x", "Body")]
    [TestCase("{{schoolName", "Body")]
    [TestCase("Subject", "{{ schoolName }}")]
    [TestCase("Subject", "Body\0")]
    public void Invalid_templates_fail(string subject, string body)
    {
        Assert.Throws<BadRequestException>(() =>
            NotificationRenderer.Validate(NotificationType.LessonScheduled, subject, body)
        );
    }

    [TestCase(NotificationType.LessonScheduled)]
    [TestCase(NotificationType.LessonRescheduled)]
    [TestCase(NotificationType.LessonReminder)]
    public void Lesson_placeholders_are_allowlisted(NotificationType type)
    {
        var result = NotificationRenderer.Render(
            type,
            "{{startsAt}}",
            "{{endsAt}}",
            new Dictionary<string, string> { ["startsAt"] = "10:00", ["endsAt"] = "11:30" }
        );

        Assert.That(result, Is.EqualTo(new NotificationContent("10:00", "11:30")));
    }

    [Test]
    public void Rendering_encodes_values_and_never_evaluates_inserted_tokens()
    {
        var content = NotificationRenderer.Render(
            NotificationType.AssessmentPassed,
            "{{schoolName}}",
            "{{appLink}}",
            new Dictionary<string, string>
            {
                ["schoolName"] = "<b>{{appLink}}</b>",
                ["appLink"] = "https://app.test/result?a=1&b=2",
            }
        );

        Assert.That(content.Subject, Is.EqualTo("&lt;b&gt;{{appLink}}&lt;/b&gt;"));
        Assert.That(content.Body, Does.Contain("&amp;"));
    }

    [Test]
    public void Rendering_rejects_unknown_missing_unsafe_and_oversize_values()
    {
        RuleAssert.Throws<BadRequestException>(
            () => NotificationRenderer.Validate(NotificationType.AssessmentFailed, "{{startsAt}}", "b"),
            ErrorMessages.PlaceholderUnknown
        );
        RuleAssert.Throws<UnprocessableEntityException>(
            () =>
                NotificationRenderer.Render(
                    NotificationType.LessonScheduled,
                    "{{schoolName}}",
                    "b",
                    new Dictionary<string, string>()
                ),
            ErrorMessages.PlaceholderMissing
        );
        foreach (var value in new[] { "javascript:alert(1)", "http://app.test", "https://user:pass@app.test" })
        {
            RuleAssert.Throws<UnprocessableEntityException>(
                () =>
                    NotificationRenderer.Render(
                        NotificationType.AssessmentPassed,
                        "a",
                        "{{appLink}}",
                        new Dictionary<string, string> { ["appLink"] = value }
                    ),
                ErrorMessages.AppLinkNotValid
            );
        }

        RuleAssert.Throws<UnprocessableEntityException>(
            () =>
                NotificationRenderer.Render(
                    NotificationType.LessonScheduled,
                    "{{schoolName}}",
                    "b",
                    new Dictionary<string, string> { ["schoolName"] = "a\nb" }
                ),
            ErrorMessages.PlaceholderValueNotValid
        );
        RuleAssert.Throws<UnprocessableEntityException>(
            () =>
                NotificationRenderer.Render(
                    NotificationType.LessonScheduled,
                    "{{schoolName}}",
                    "b",
                    new Dictionary<string, string> { ["schoolName"] = new('a', 501) }
                ),
            ErrorMessages.ContentTooLong
        );
        RuleAssert.Throws<BadRequestException>(
            () =>
                NotificationTemplate.Create(Guid.Empty, Guid.NewGuid(), NotificationType.LessonReminder, "a", "b", Now),
            ErrorMessages.RequestNotValid
        );
    }
}
