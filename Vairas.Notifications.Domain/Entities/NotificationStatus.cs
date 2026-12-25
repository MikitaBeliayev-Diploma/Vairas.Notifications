namespace Vairas.Notifications.Domain.Entities;

public enum NotificationStatus
{
    Pending,
    Sending,
    Sent,
    Failed,
    Cancelled,
    DeliveryUnknown,
}
