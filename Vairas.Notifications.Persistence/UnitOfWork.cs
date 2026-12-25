namespace Vairas.Notifications.Persistence;

public sealed class UnitOfWork(NotificationDbContext db, string connectionString, string deliveryConnectionString)
    : IUnitOfWork
{
    /// <summary>All writers of one school take the same advisory lock; the number separates it from other locks.</summary>
    private const int SchoolLockSeed = 8;
    private const string DeliveryNotConfigured = "The connection of the workers is not configured.";

    public Task<IUnitOfWorkTransaction> BeginTransactionAsync(Guid schoolId, bool write, CancellationToken ct)
    {
        return BeginAsync(connectionString, schoolId, write, ct);
    }

    public Task<IUnitOfWorkTransaction> BeginDeliveryTransactionAsync(Guid schoolId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(deliveryConnectionString))
        {
            throw new InvalidOperationException(DeliveryNotConfigured);
        }

        // A worker always writes, so it always waits for the other writers of the school.
        return BeginAsync(deliveryConnectionString, schoolId, write: true, ct);
    }

    /// <summary>EF Core cannot ask the server for its clock, so this is a raw statement.</summary>
    public Task<DateTimeOffset> GetDatabaseTimeAsync(CancellationToken ct)
    {
        return db.Database.SqlQueryRaw<DateTimeOffset>("SELECT clock_timestamp() AS \"Value\"").SingleAsync(ct);
    }

    /// <summary>
    /// The context connects with the role the transaction belongs to; the connection is closed again when the
    /// transaction ends. The three statements below have no equivalent in EF Core, so they stay raw SQL. All of
    /// them last until the transaction ends.
    /// </summary>
    private async Task<IUnitOfWorkTransaction> BeginAsync(
        string connection,
        Guid schoolId,
        bool write,
        CancellationToken ct
    )
    {
        var school = schoolId.ToString("D");
        db.Database.SetConnectionString(connection);
        var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            // Row-level security shows only the rows of this school; without the setting no row is visible.
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.school_id',{school},true)", ct);
            // A statement waits for a lock a few seconds at most instead of hanging.
            await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout='5s'", ct);
            if (write)
            {
                // The lock serializes the commands and the workers of a school, also when there is no row to lock
                // yet: the creation of a template, the claim of an operation ID, the preparation of a notification.
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_xact_lock(hashtextextended({school},{SchoolLockSeed}))",
                    ct
                );
            }

            db.ChangeTracker.QueryTrackingBehavior = write
                ? QueryTrackingBehavior.TrackAll
                : QueryTrackingBehavior.NoTracking;
            return new UnitOfWorkTransaction(db, transaction);
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }
}
