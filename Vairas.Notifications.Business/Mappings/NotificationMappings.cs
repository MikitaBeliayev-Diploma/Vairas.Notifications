namespace Vairas.Notifications.Business.Mappings;

public static class NotificationMappings
{
    public static NotificationStatusDto ToStatusDto(this Notification notification)
    {
        return new(notification.NotificationId, notification.Status, notification.Revision);
    }

    /// <summary>The line of the administrator's list: no text and no address.</summary>
    public static NotificationListItemDto ToListItemDto(this Notification notification)
    {
        return new(
            notification.NotificationId,
            notification.Type,
            notification.RecipientUserId,
            notification.Status,
            notification.AttemptCount,
            notification.ScheduledAt,
            notification.SentAt,
            notification.FailureCode,
            notification.UpdatedAt
        );
    }
}
