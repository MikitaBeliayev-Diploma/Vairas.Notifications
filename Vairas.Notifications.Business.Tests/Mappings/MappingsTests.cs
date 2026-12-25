namespace Vairas.Notifications.Business.Tests.Mappings;

[TestFixture, Category("Unit")]
public sealed class MappingsTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void A_template_is_shown_with_its_text_state_and_audience()
    {
        var template = NotificationTemplate.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            NotificationType.LessonCancelled,
            "Subject",
            "Body",
            Now,
            TemplateAudiences.Student
        );

        Assert.That(
            template.ToDto(),
            Is.EqualTo(
                new TemplateDto(
                    template.TemplateId,
                    NotificationType.LessonCancelled,
                    "Subject",
                    "Body",
                    TemplateStatus.Active,
                    1,
                    Now,
                    Now,
                    TemplateAudiences.Student
                )
            )
        );
    }

    [Test]
    public void A_notification_is_listed_without_its_text_and_address()
    {
        var notification = new Notification
        {
            SchoolId = Guid.NewGuid(),
            NotificationId = Guid.NewGuid(),
            RecipientUserId = Guid.NewGuid(),
            Type = NotificationType.AssessmentFailed,
            Subject = "Private subject",
            Body = "Private body",
            DestinationAddress = "private@example.test",
            SourceId = Guid.NewGuid(),
            SourceEventId = Guid.NewGuid(),
            Status = NotificationStatus.Failed,
            Revision = 4,
            AttemptCount = 3,
            ScheduledAt = Now,
            FailureCode = FailureCodes.ProviderRejected,
            UpdatedAt = Now.AddMinutes(6),
        };

        var item = notification.ToListItemDto();

        Assert.Multiple(() =>
        {
            Assert.That(
                item,
                Is.EqualTo(
                    new NotificationListItemDto(
                        notification.NotificationId,
                        NotificationType.AssessmentFailed,
                        notification.RecipientUserId,
                        NotificationStatus.Failed,
                        3,
                        Now,
                        null,
                        FailureCodes.ProviderRejected,
                        Now.AddMinutes(6)
                    )
                )
            );
            Assert.That(
                notification.ToStatusDto(),
                Is.EqualTo(new NotificationStatusDto(notification.NotificationId, NotificationStatus.Failed, 4))
            );
            Assert.That(JsonSerializer.Serialize(item, StoredJson.Options), Does.Not.Contain("rivate"));
        });
    }

    [Test]
    public void A_saved_answer_is_returned_as_a_repetition_and_an_unreadable_one_is_a_fault()
    {
        var receipt = new OperationReceipt
        {
            SchoolId = Guid.NewGuid(),
            OperationId = Guid.NewGuid(),
            ActorUserId = Guid.NewGuid(),
            TargetId = Guid.NewGuid(),
            ResponseJson =
                "{\"notificationId\":\"11111111-1111-1111-1111-111111111111\",\"status\":\"Cancelled\",\"revision\":2}",
        };
        var empty = new OperationReceipt
        {
            SchoolId = receipt.SchoolId,
            OperationId = receipt.OperationId,
            ActorUserId = receipt.ActorUserId,
            TargetId = receipt.TargetId,
            ResponseJson = "null",
        };

        var answer = receipt.ToReplayedDto<NotificationStatusDto>();

        Assert.Multiple(() =>
        {
            Assert.That(answer.Replayed, Is.True);
            Assert.That(answer.OperationId, Is.EqualTo(receipt.OperationId));
            Assert.That(answer.Resource.Status, Is.EqualTo(NotificationStatus.Cancelled));
            Assert.Throws<InvalidOperationException>(() => empty.ToReplayedDto<NotificationStatusDto>());
        });
    }
}
