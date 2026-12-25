namespace Vairas.Notifications.Business.Tests.Models;

[TestFixture, Category("Unit")]
public sealed class NotificationActorTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid School = Guid.NewGuid();

    [Test]
    public void A_member_of_the_school_is_not_yet_its_administrator()
    {
        var member = new NotificationActor(School, Guid.NewGuid(), false, Now.AddSeconds(20), "verified");
        var administrator = member with { Administrator = true };

        Assert.Multiple(() =>
        {
            Assert.DoesNotThrow(() => member.RequireMemberOf(School));
            Assert.Throws<ForbiddenException>(() => member.RequireAdministratorOf(School));
            Assert.DoesNotThrow(() => administrator.RequireAdministratorOf(School));
            Assert.Throws<ForbiddenException>(() => administrator.RequireAdministratorOf(Guid.NewGuid()));
        });
    }

    [Test]
    public void A_check_is_trusted_while_it_is_valid_and_not_suspiciously_long()
    {
        var actor = new NotificationActor(School, Guid.NewGuid(), true, Now.AddSeconds(30), "verified");

        Assert.Multiple(() =>
        {
            Assert.DoesNotThrow(() => actor.RequireFresh(Now));
            Assert.DoesNotThrow(() => actor.RequireFresh(Now.AddSeconds(29)));
            Assert.Throws<ServiceUnavailableException>(() => actor.RequireFresh(Now.AddSeconds(30)));
            Assert.Throws<ServiceUnavailableException>(() => actor.RequireFresh(Now.AddSeconds(-2)));
        });
    }
}
