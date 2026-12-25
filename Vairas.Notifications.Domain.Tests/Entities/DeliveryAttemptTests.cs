namespace Vairas.Notifications.Domain.Tests.Entities;

[TestFixture, Category("Unit")]
public sealed class DeliveryAttemptTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void An_unknown_attempt_may_still_get_its_answer_but_a_resolved_one_may_not()
    {
        var attempt = new DeliveryAttempt
        {
            SchoolId = Guid.NewGuid(),
            AttemptId = Guid.NewGuid(),
            NotificationId = Guid.NewGuid(),
            Number = 1,
            ProviderKey = "key",
            StartedAt = Now,
        };

        attempt.Finish(AttemptStatus.Unknown, Now.AddSeconds(1), null, "GMAIL_ACKNOWLEDGEMENT_LOST");

        Assert.That(attempt.IsUnresolved, Is.True);

        attempt.Finish(AttemptStatus.Accepted, Now.AddSeconds(2), "provider-message", null);

        Assert.Multiple(() =>
        {
            Assert.That(attempt.IsUnresolved, Is.False);
            Assert.That(attempt.Status, Is.EqualTo(AttemptStatus.Accepted));
            Assert.That(attempt.FinishedAt, Is.EqualTo(Now.AddSeconds(2)));
            Assert.That(attempt.ProviderMessageId, Is.EqualTo("provider-message"));
            Assert.That(attempt.ErrorCode, Is.Null);
        });
        RuleAssert.Throws<ConflictException>(
            () => attempt.Finish(AttemptStatus.Rejected, Now.AddSeconds(3), null, "GMAIL_REJECTED"),
            ErrorMessages.AttemptAlreadyResolved
        );
    }
}
