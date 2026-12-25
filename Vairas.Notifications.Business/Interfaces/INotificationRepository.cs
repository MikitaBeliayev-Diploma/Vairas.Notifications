namespace Vairas.Notifications.Business.Interfaces;

/// <summary>Notifications and their delivery attempts.</summary>
public interface INotificationRepository
{
    Task<Notification?> FindAsync(Guid schoolId, Guid notificationId, CancellationToken ct);

    /// <summary>The notifications of a school, the latest scheduled first, optionally only those due before a moment.</summary>
    Task<IReadOnlyList<Notification>> ListAsync(Guid schoolId, int limit, DateTimeOffset? before, CancellationToken ct);

    /// <summary>The notifications about one lesson or assessment that still wait for delivery.</summary>
    Task<IReadOnlyList<Notification>> ListPendingOfSourceAsync(
        Guid schoolId,
        string sourceContext,
        Guid sourceId,
        CancellationToken ct
    );

    /// <summary>Whether the same message for the same recipient was already prepared, in any state.</summary>
    Task<bool> ExistsAsync(Guid schoolId, Guid recipientUserId, string dispatchKey, CancellationToken ct);
    void Add(Notification notification);
    Task<DeliveryAttempt?> FindLatestAttemptAsync(Guid schoolId, Guid notificationId, CancellationToken ct);
    void AddAttempt(DeliveryAttempt attempt);
}
