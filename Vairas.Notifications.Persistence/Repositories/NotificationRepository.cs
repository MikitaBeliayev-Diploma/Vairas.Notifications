namespace Vairas.Notifications.Persistence.Repositories;

public sealed class NotificationRepository(NotificationDbContext db) : INotificationRepository
{
    public Task<Notification?> FindAsync(Guid schoolId, Guid notificationId, CancellationToken ct)
    {
        return db.Notifications.SingleOrDefaultAsync(
            x => x.SchoolId == schoolId && x.NotificationId == notificationId,
            ct
        );
    }

    public async Task<IReadOnlyList<Notification>> ListAsync(
        Guid schoolId,
        int limit,
        DateTimeOffset? before,
        CancellationToken ct
    )
    {
        return await db
            .Notifications.Where(x => x.SchoolId == schoolId && (before == null || x.ScheduledAt < before))
            .OrderByDescending(x => x.ScheduledAt)
            .ThenByDescending(x => x.NotificationId)
            .Take(limit)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Notification>> ListPendingOfSourceAsync(
        Guid schoolId,
        string sourceContext,
        Guid sourceId,
        CancellationToken ct
    )
    {
        return await db
            .Notifications.Where(x =>
                x.SchoolId == schoolId
                && x.SourceContext == sourceContext
                && x.SourceId == sourceId
                && x.Status == NotificationStatus.Pending
            )
            .ToListAsync(ct);
    }

    public async Task<bool> ExistsAsync(Guid schoolId, Guid recipientUserId, string dispatchKey, CancellationToken ct)
    {
        // A notification added earlier in the same transaction is not in the database yet.
        var added = db.Notifications.Local.Any(x =>
            x.SchoolId == schoolId && x.RecipientUserId == recipientUserId && x.DispatchKey == dispatchKey
        );
        return added
            || await db.Notifications.AnyAsync(
                x => x.SchoolId == schoolId && x.RecipientUserId == recipientUserId && x.DispatchKey == dispatchKey,
                ct
            );
    }

    public void Add(Notification notification)
    {
        db.Notifications.Add(notification);
    }

    public Task<DeliveryAttempt?> FindLatestAttemptAsync(Guid schoolId, Guid notificationId, CancellationToken ct)
    {
        return db
            .DeliveryAttempts.Where(x => x.SchoolId == schoolId && x.NotificationId == notificationId)
            .OrderByDescending(x => x.Number)
            .FirstOrDefaultAsync(ct);
    }

    public void AddAttempt(DeliveryAttempt attempt)
    {
        db.DeliveryAttempts.Add(attempt);
    }
}
