namespace Vairas.Notifications.Tests.Database;

/// <summary>
/// What the database itself refuses, whatever the service code does: rows of another school, changes of receipts
/// and of prepared messages, and anything the role of the workers has no business with.
/// </summary>
[TestFixture, Category("Integration"), NonParallelizable]
public sealed class TenantIsolationTests : SourceEventTestBase
{
    private static CreateTemplateRequest Create
    {
        get
        {
            return new(
                NotificationType.LessonScheduled,
                "Lesson at {{startsAt}}",
                "Open {{appLink}} for {{schoolName}}"
            );
        }
    }

    [Test]
    public async Task Runtime_RLS_permissions_and_immutable_receipts_are_enforced_by_PostgreSQL()
    {
        var operation = Guid.NewGuid();
        await Expect(HttpStatusCode.Created, CreateTemplate(Create, operation));
        await using var connection = new NpgsqlConnection(Env.Database.RuntimeConnection);
        await connection.OpenAsync();
        await using (
            var count = new NpgsqlCommand("SELECT count(*) FROM notifications.notification_template", connection)
        )
        {
            Assert.That(await count.ExecuteScalarAsync(), Is.EqualTo(0L));
        }

        await using (var scope = new NpgsqlCommand("SELECT set_config('app.school_id',@school,false)", connection))
        {
            scope.Parameters.AddWithValue("school", Env.School.ToString());
            await scope.ExecuteNonQueryAsync();
        }

        await using (
            var count = new NpgsqlCommand("SELECT count(*) FROM notifications.notification_template", connection)
        )
        {
            Assert.That(await count.ExecuteScalarAsync(), Is.EqualTo(1L));
        }

        await using (
            var update = new NpgsqlCommand(
                "UPDATE notifications.notification_operation SET outcome_code='tampered'",
                connection
            )
        )
        {
            Assert.That(
                Assert.ThrowsAsync<PostgresException>(async () => await update.ExecuteNonQueryAsync())!.SqlState,
                Is.EqualTo("42501")
            );
        }

        var immutable = Assert.ThrowsAsync<PostgresException>(async () =>
            await TestDatabase.ExecuteAsync(
                Env.Database.OwnerConnection,
                $"UPDATE notifications.notification_operation SET outcome_code='tampered' WHERE operation_id='{operation}'"
            )
        );
        Assert.That(immutable!.SqlState, Is.EqualTo("P0001"));
    }

    [Test]
    public async Task Stored_snapshots_cannot_be_rewritten_and_template_changes_do_not_change_history()
    {
        var template = Guid.NewGuid();
        var notification = Guid.NewGuid();
        await Expect(HttpStatusCode.Created, CreateTemplate(Create, template));
        await SeedNotificationAsync(notification, Env.User, template: template);
        await Expect(HttpStatusCode.OK, UpdateTemplate(template, new("New", "New body", 1)));
        var error = Assert.ThrowsAsync<PostgresException>(async () =>
            await TestDatabase.ExecuteAsync(
                Env.Database.OwnerConnection,
                $"UPDATE notifications.notification SET subject='tampered',revision=revision+1 WHERE notification_id='{notification}'"
            )
        );
        Assert.That(error!.SqlState, Is.EqualTo("P0001"));
        Assert.That((await NotificationAsync(notification)).Subject, Is.EqualTo("Immutable subject"));
    }

    [Test]
    public async Task Worker_permissions_cannot_modify_templates_receipts_or_foreign_tenant_state()
    {
        var notice = await PreparedNoticeAsync();
        await using var connection = new NpgsqlConnection(Env.Database.WorkerConnection);
        await connection.OpenAsync();
        // A worker that works for another school does not see the notification.
        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await using var scope = new NpgsqlCommand(
                "SELECT set_config('app.school_id',@school,true)",
                connection,
                transaction
            );
            scope.Parameters.AddWithValue("school", Guid.NewGuid().ToString());
            await scope.ExecuteNonQueryAsync();
            await using var read = new NpgsqlCommand(
                "SELECT count(*) FROM notifications.notification WHERE notification_id=@id",
                connection,
                transaction
            );
            read.Parameters.AddWithValue("id", notice.NotificationId);
            Assert.That(await read.ExecuteScalarAsync(), Is.EqualTo(0L));
        }

        foreach (
            var sql in new[]
            {
                "UPDATE notifications.notification_template SET subject_template='tampered'",
                "DELETE FROM notifications.notification",
                "SELECT * FROM notifications.notification_operation",
            }
        )
        {
            await using var command = new NpgsqlCommand(sql, connection);
            Assert.That(
                Assert.ThrowsAsync<PostgresException>(async () => await command.ExecuteNonQueryAsync())!.SqlState,
                Is.EqualTo("42501")
            );
        }

        var queue = new WorkQueueRepository(Env.Database.WorkerConnection);
        var stats = await queue.GetStatsAsync(default);
        Assert.That(stats.Pending, Is.GreaterThanOrEqualTo(2));
        Assert.That(await queue.ListDueAsync(50, default), Is.Not.Empty);
    }
}
