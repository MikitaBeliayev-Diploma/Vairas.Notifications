namespace Vairas.Notifications.Business.Interfaces;

/// <summary>Moves one notification a step further: submits it, asks about an unknown submission or gives it up.</summary>
public interface IDeliveryProcessor
{
    /// <returns>The state the notification is left in; null when the school has no such notification.</returns>
    Task<NotificationStatus?> ProcessAsync(WorkItem work, CancellationToken ct);
}
