namespace Vairas.Notifications.Business.Tests.Services;

/// <summary>The answer of a command is stored as JSON and read again at a repetition, possibly years later.</summary>
[TestFixture, Category("Unit")]
public sealed class StoredJsonTests
{
    private static readonly Guid TemplateId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly DateTimeOffset Created = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void A_stored_template_keeps_its_field_names_and_writes_kinds_as_text()
    {
        var template = new TemplateDto(
            TemplateId,
            NotificationType.LessonScheduled,
            "Subject",
            "Body",
            TemplateStatus.Active,
            2,
            Created,
            Created.AddSeconds(1)
        );

        Assert.That(
            JsonSerializer.Serialize(template, StoredJson.Options),
            Is.EqualTo(
                "{\"templateId\":\"11111111-1111-1111-1111-111111111111\",\"type\":\"LessonScheduled\","
                    + "\"subjectTemplate\":\"Subject\",\"bodyTemplate\":\"Body\",\"status\":\"Active\",\"revision\":2,"
                    + "\"createdAt\":\"2026-11-24T12:00:00+00:00\",\"updatedAt\":\"2026-11-24T12:00:01+00:00\","
                    + "\"audience\":\"All\"}"
            )
        );
    }

    [Test]
    public void An_answer_stored_before_audiences_existed_is_read_as_a_template_for_everybody()
    {
        const string stored =
            "{\"templateId\":\"11111111-1111-1111-1111-111111111111\",\"type\":\"LessonScheduled\","
            + "\"subjectTemplate\":\"Subject\",\"bodyTemplate\":\"Body\",\"status\":\"Active\",\"revision\":2,"
            + "\"createdAt\":\"2026-11-24T12:00:00+00:00\",\"updatedAt\":\"2026-11-24T12:00:01+00:00\"}";

        var template = JsonSerializer.Deserialize<TemplateDto>(stored, StoredJson.Options)!;

        Assert.Multiple(() =>
        {
            Assert.That(template.TemplateId, Is.EqualTo(TemplateId));
            Assert.That(template.Audience, Is.EqualTo(TemplateAudiences.All));
        });
    }

    [Test]
    public void A_stored_status_is_written_as_text_and_numbers_are_not_read_as_kinds()
    {
        var status = new NotificationStatusDto(TemplateId, NotificationStatus.Cancelled, 2);

        Assert.Multiple(() =>
        {
            Assert.That(
                JsonSerializer.Serialize(status, StoredJson.Options),
                Is.EqualTo(
                    "{\"notificationId\":\"11111111-1111-1111-1111-111111111111\",\"status\":\"Cancelled\",\"revision\":2}"
                )
            );
            Assert.Throws<JsonException>(() =>
                JsonSerializer.Deserialize<NotificationStatusDto>(
                    "{\"notificationId\":\"11111111-1111-1111-1111-111111111111\",\"status\":4,\"revision\":2}",
                    StoredJson.Options
                )
            );
            Assert.Throws<JsonException>(
                () => JsonSerializer.Deserialize<NotificationStatusDto>("{\"revision\":2}", StoredJson.Options),
                "An answer without its required fields is not an answer."
            );
        });
    }
}
