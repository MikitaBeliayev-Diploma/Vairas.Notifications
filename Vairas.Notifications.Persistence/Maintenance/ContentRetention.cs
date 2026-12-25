namespace Vairas.Notifications.Persistence.Maintenance;

/// <summary>
/// Explicit maintenance of the login that owns the tables: removes the text and the address of old finished
/// notifications and keeps the record that they existed. It works in batches; run it again until nothing is left.
/// </summary>
public static class ContentRetention
{
    private const int EarliestCutoffYear = 2000;
    private const int MaxReasonLength = 500;
    private const string ArgumentsNotValid = "Supply an explicit past UTC cutoff and maintenance reason.";
    private const string OwnerRequired = "Content retention requires the table-owning migration login.";

    private const string Purgeable =
        "status IN ('Sent','Failed','Cancelled') AND updated_at<@cutoff AND content_purged_at IS NULL";

    /// <summary>
    /// Returns how many notifications were purged, or would be purged by the next batch when
    /// <paramref name="apply"/> is false; then nothing is changed.
    /// </summary>
    public static async Task<int> RunAsync(
        string ownerConnection,
        DateTimeOffset cutoff,
        string reason,
        bool apply,
        CancellationToken ct = default
    )
    {
        if (
            cutoff > DateTimeOffset.UtcNow
            || cutoff.Year < EarliestCutoffYear
            || string.IsNullOrWhiteSpace(reason)
            || reason.Length > MaxReasonLength
        )
        {
            throw new ArgumentException(ArgumentsNotValid);
        }

        await using var connection = new NpgsqlConnection(ownerConnection);
        await connection.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await RequireOwnerAsync(connection, transaction, ct);
        // The owner sees the rows of every school only while row-level security is not forced on it. The change is
        // part of the transaction: it is restored below, and a rollback undoes it too.
        await ExecuteAsync(
            connection,
            transaction,
            "SET LOCAL lock_timeout='5s'; SELECT pg_advisory_xact_lock(739215689); ALTER TABLE notifications.notification NO FORCE ROW LEVEL SECURITY",
            ct
        );
        if (!apply)
        {
            return await CountAsync(connection, transaction, cutoff, ct);
        }

        // The guard trigger does not let the text of a notification change, so it is off while the batch is purged.
        await ExecuteAsync(
            connection,
            transaction,
            "ALTER TABLE notifications.notification DISABLE TRIGGER n_guard",
            ct
        );
        var affected = await PurgeAsync(connection, transaction, cutoff, ct);
        await ExecuteAsync(
            connection,
            transaction,
            "ALTER TABLE notifications.notification ENABLE TRIGGER n_guard; ALTER TABLE notifications.notification FORCE ROW LEVEL SECURITY",
            ct
        );
        await RecordRunAsync(connection, transaction, cutoff, affected, reason, ct);
        await transaction.CommitAsync(ct);
        return affected;
    }

    private static async Task RequireOwnerAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        CancellationToken ct
    )
    {
        await using var command = new NpgsqlCommand(
            "SELECT relowner=(SELECT oid FROM pg_roles WHERE rolname=current_user) FROM pg_class WHERE oid='notifications.notification'::regclass",
            connection,
            transaction
        );
        if (await command.ExecuteScalarAsync(ct) is not true)
        {
            throw new InvalidOperationException(OwnerRequired);
        }
    }

    private static async Task<int> CountAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        DateTimeOffset cutoff,
        CancellationToken ct
    )
    {
        await using var command = new NpgsqlCommand(
            "SELECT least(count(*),1000)::int FROM notifications.notification WHERE " + Purgeable,
            connection,
            transaction
        );
        command.Parameters.AddWithValue("cutoff", cutoff.ToUniversalTime());
        return (int)(await command.ExecuteScalarAsync(ct))!;
    }

    private static async Task<int> PurgeAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        DateTimeOffset cutoff,
        CancellationToken ct
    )
    {
        await using var command = new NpgsqlCommand(
            $"""
            WITH batch AS (SELECT school_id,notification_id FROM notifications.notification
              WHERE {Purgeable}
              ORDER BY updated_at,school_id,notification_id LIMIT 1000)
            UPDATE notifications.notification n SET subject='[retained receipt]',body='[content removed by retention]',destination_address='removed@invalid.test',content_purged_at=clock_timestamp()
            FROM batch b WHERE n.school_id=b.school_id AND n.notification_id=b.notification_id
            """,
            connection,
            transaction
        );
        command.Parameters.AddWithValue("cutoff", cutoff.ToUniversalTime());
        return await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task RecordRunAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        DateTimeOffset cutoff,
        int affected,
        string reason,
        CancellationToken ct
    )
    {
        await using var command = new NpgsqlCommand(
            "INSERT INTO notifications.notification_retention_run VALUES(@id,@cutoff,@affected,clock_timestamp(),current_user,@reason)",
            connection,
            transaction
        );
        command.Parameters.AddWithValue("id", Guid.NewGuid());
        command.Parameters.AddWithValue("cutoff", cutoff.ToUniversalTime());
        command.Parameters.AddWithValue("affected", affected);
        command.Parameters.AddWithValue("reason", reason);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task ExecuteAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string sql,
        CancellationToken ct
    )
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync(ct);
    }
}
