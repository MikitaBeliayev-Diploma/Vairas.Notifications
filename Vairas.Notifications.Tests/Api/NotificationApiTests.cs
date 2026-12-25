namespace Vairas.Notifications.Tests.Api;

/// <summary>What a school sees of its prepared notifications, and the cancellation of one that still waits.</summary>
[TestFixture, Category("Integration"), NonParallelizable]
public sealed class NotificationApiTests : IntegrationTestBase
{
    [Test]
    public async Task Cancellation_is_atomic_replayable_and_hides_private_content()
    {
        var id = Guid.NewGuid();
        await SeedNotificationAsync(id, Env.User);
        var route = $"{Notifications}/{id}";
        var status = await ReadText(Send(HttpMethod.Get, route));
        Assert.That(
            JsonSerializer.Deserialize<NotificationStatusResponse>(status, Json)!.Status,
            Is.EqualTo(NotificationStatus.Pending)
        );
        Assert.That(status, Does.Not.Contain("example.test").And.Not.Contain("Immutable"));
        // AC-027: the administrator's list shows the delivery state, never the text or the address.
        var list = await ReadText(Send(HttpMethod.Get, $"{Notifications}?limit=10"));
        var listed = JsonSerializer.Deserialize<NotificationListItemResponse[]>(list, Json)!;
        Assert.That(listed.Single(x => x.NotificationId == id).Status, Is.EqualTo(NotificationStatus.Pending));
        Assert.That(list, Does.Not.Contain("example.test").And.Not.Contain("Immutable"));
        var before = Uri.EscapeDataString(listed.Min(x => x.ScheduledAt).ToString("O"));
        var earlier = await Read<NotificationListItemResponse[]>(
            Send(HttpMethod.Get, $"{Notifications}?before={before}")
        );
        Assert.That(earlier.Any(x => x.NotificationId == id), Is.False);
        var operation = Guid.NewGuid();
        var cancelled = await Read<CommandResponse<NotificationStatusResponse>>(Cancel(id, 1, operation));
        Assert.That(cancelled.Resource.Status, Is.EqualTo(NotificationStatus.Cancelled));
        var replay = await Read<CommandResponse<NotificationStatusResponse>>(Cancel(id, 1, operation));
        Assert.That(replay.Replayed, Is.True);
        await Problem(Cancel(id, 2), 409, "RESOURCE_CONFLICT", ErrorMessages.CancellationTooLate);
    }

    [TestCase("Sending")]
    [TestCase("DeliveryUnknown")]
    public async Task In_flight_and_unknown_cannot_be_cancelled(string state)
    {
        var id = Guid.NewGuid();
        await SeedNotificationAsync(id, Env.User, state);

        await Problem(Cancel(id, 1), 409, "RESOURCE_CONFLICT", ErrorMessages.CancellationTooLate);
    }

    [Test]
    public async Task Recipient_reads_own_status_but_foreign_recipient_and_school_are_concealed()
    {
        var own = Guid.NewGuid();
        var other = Guid.NewGuid();
        var foreign = Guid.NewGuid();
        await SeedNotificationAsync(own, Env.User);
        await SeedNotificationAsync(other, Guid.NewGuid());
        await SeedNotificationAsync(foreign, Env.User, school: Guid.NewGuid());
        Env.Dependencies.Administrator = false;

        await Expect(HttpStatusCode.OK, Send(HttpMethod.Get, $"{Notifications}/{own}"));
        foreach (var id in new[] { other, foreign, Guid.NewGuid() })
        {
            await Problem(Send(HttpMethod.Get, $"{Notifications}/{id}"), 404, "NOT_FOUND");
        }

        await Problem(Send(HttpMethod.Get, Templates), 403, "ACCESS_DENIED");
    }
}
