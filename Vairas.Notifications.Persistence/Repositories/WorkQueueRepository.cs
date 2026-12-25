namespace Vairas.Notifications.Persistence.Repositories;

/// <summary>
/// The workers look for work across all schools, but row-level security shows a query only the rows of one school.
/// The work table is kept by a trigger, holds nothing but identifiers and times, and has no row-level security.
/// Only the role of the workers may read it, so this repository opens connections of its own with that role and
/// does not use the database context of the service.
/// </summary>
public sealed class WorkQueueRepository(string deliveryConnectionString) : IWorkQueueRepository
{
    private const int MaxBatch = 100;
    private const int MaxDeferSeconds = 3600;

    public async Task<IReadOnlyList<WorkItem>> ListDueAsync(int limit, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            "SELECT school_id,notification_id FROM notifications.notification_work WHERE available_at<=clock_timestamp() ORDER BY available_at,school_id,notification_id LIMIT @take",
            connection
        );
        command.Parameters.AddWithValue("take", Math.Clamp(limit, 1, MaxBatch));
        await using var reader = await command.ExecuteReaderAsync(ct);
        var items = new List<WorkItem>();
        while (await reader.ReadAsync(ct))
        {
            items.Add(new(reader.GetGuid(0), reader.GetGuid(1)));
        }

        return items;
    }

    public async Task<DeliveryStats> GetStatsAsync(CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FILTER (WHERE status='Pending'), count(*) FILTER (WHERE status='DeliveryUnknown'), coalesce(extract(epoch FROM clock_timestamp()-min(available_at) FILTER (WHERE status='Pending' AND available_at<=clock_timestamp())),0)::float8 FROM notifications.notification_work",
            connection
        );
        await using var reader = await command.ExecuteReaderAsync(ct);
        await reader.ReadAsync(ct);
        return new(reader.GetInt64(0), reader.GetInt64(1), Math.Max(0, reader.GetDouble(2)));
    }

    public async Task DeferAsync(WorkItem item, int seconds, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            "UPDATE notifications.notification_work SET available_at=clock_timestamp()+make_interval(secs=>@seconds) WHERE school_id=@school AND notification_id=@notification",
            connection
        );
        command.Parameters.AddWithValue("seconds", Math.Clamp(seconds, 1, MaxDeferSeconds));
        command.Parameters.AddWithValue("school", item.SchoolId);
        command.Parameters.AddWithValue("notification", item.NotificationId);
        await command.ExecuteNonQueryAsync(ct);
    }

    private async Task<NpgsqlConnection> OpenAsync(CancellationToken ct)
    {
        var connection = new NpgsqlConnection(deliveryConnectionString);
        try
        {
            await connection.OpenAsync(ct);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }
}
