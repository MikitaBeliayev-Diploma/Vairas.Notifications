namespace Vairas.Notifications.Tests.Database;

/// <summary>The maintenance that removes the text and the address of old finished notifications.</summary>
[TestFixture, Category("Integration"), NonParallelizable]
public sealed class ContentRetentionTests : SourceEventTestBase
{
    [Test]
    public async Task Content_retention_is_explicit_owner_only_terminal_only_and_preserves_deduplication()
    {
        var message = LessonEvent();
        var contactRevision = Env.Dependencies.ContactRevisionOf(Recipient);
        await using (var connection = new NpgsqlConnection(Env.Database.OwnerConnection))
        {
            await connection.OpenAsync();
            foreach (var type in new[] { NotificationType.LessonScheduled, NotificationType.LessonReminder })
            {
                var id = Guid.NewGuid();
                var sent = type == NotificationType.LessonScheduled;
                await using var seed = new NpgsqlCommand(
                    """
                    INSERT INTO notifications.notification(school_id,notification_id,recipient_user_id,notification_type,subject,body,destination_address,contact_revision,
                      source_context,source_id,source_revision,source_event_id,dispatch_key,scheduled_at,status,revision,attempt_count,sent_at,created_at,updated_at)
                    VALUES(@s,@id,@user,@type,'Old retained subject','Old retained body','synthetic@example.test',@contact,'Scheduling',@source,1,@event,@key,
                      CASE WHEN @sent THEN statement_timestamp()-interval '7 days' ELSE @due END,CASE WHEN @sent THEN 'Sent' ELSE 'Pending' END,1,
                      CASE WHEN @sent THEN 1 ELSE 0 END,CASE WHEN @sent THEN statement_timestamp()-interval '6 days' ELSE NULL END,
                      statement_timestamp()-interval '7 days',statement_timestamp()-interval '6 days')
                    """,
                    connection
                );
                seed.Parameters.AddWithValue("s", Env.School);
                seed.Parameters.AddWithValue("id", id);
                seed.Parameters.AddWithValue("user", Recipient);
                seed.Parameters.AddWithValue("type", type.ToString());
                seed.Parameters.AddWithValue("contact", contactRevision);
                seed.Parameters.AddWithValue("source", Source);
                seed.Parameters.AddWithValue("event", message.EventId);
                seed.Parameters.AddWithValue(
                    "key",
                    Notification.ComputeDispatchKey(SourceContexts.Scheduling, Source, 1, type, contactRevision)
                );
                seed.Parameters.AddWithValue("sent", sent);
                seed.Parameters.AddWithValue("due", Fact.StartsAt!.Value.AddDays(-1));
                await seed.ExecuteNonQueryAsync();
                if (sent)
                {
                    await using var attempt = new NpgsqlCommand(
                        """
                        INSERT INTO notifications.notification_delivery_attempt(school_id,attempt_id,notification_id,attempt_no,provider_key,status,started_at,finished_at)
                        VALUES(@s,@attempt,@id,1,@key,'Accepted',statement_timestamp()-interval '7 days',statement_timestamp()-interval '6 days')
                        """,
                        connection
                    );
                    attempt.Parameters.AddWithValue("s", Env.School);
                    attempt.Parameters.AddWithValue("attempt", Guid.NewGuid());
                    attempt.Parameters.AddWithValue("id", id);
                    attempt.Parameters.AddWithValue("key", Notification.ProviderKey(Env.School, id, 1));
                    await attempt.ExecuteNonQueryAsync();
                }
            }
        }

        await ConsumeAsync(message);
        var row = (await NotificationsAsync()).Single(x => x.Type == NotificationType.LessonScheduled);
        var cutoff = DateTimeOffset.UtcNow.AddDays(-1);
        var preview = await ContentRetention.RunAsync(
            Env.Database.OwnerConnection,
            cutoff,
            "synthetic retention test",
            false
        );
        Assert.That(preview, Is.EqualTo(1));
        Assert.That(
            (await NotificationAsync(row.NotificationId)).DestinationAddress,
            Is.EqualTo("synthetic@example.test")
        );
        Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await ContentRetention.RunAsync(Env.Database.WorkerConnection, cutoff, "forbidden", true)
        );
        await ContentRetention.RunAsync(Env.Database.OwnerConnection, cutoff, "synthetic retention test", true);
        var terminal = await NotificationAsync(row.NotificationId);
        Assert.That(terminal.DestinationAddress, Is.EqualTo("removed@invalid.test"));
        Assert.That(terminal.Status, Is.EqualTo(NotificationStatus.Sent));
        Assert.That(
            (await NotificationsAsync()).Single(x => x.Type == NotificationType.LessonReminder).DestinationAddress,
            Is.EqualTo("synthetic@example.test")
        );
        await ConsumeAsync(message with { EventId = Guid.NewGuid() });
        Assert.That(
            await NotificationsAsync(),
            Has.Length.EqualTo(2),
            "Terminal intent keys must survive content retention."
        );
    }
}
