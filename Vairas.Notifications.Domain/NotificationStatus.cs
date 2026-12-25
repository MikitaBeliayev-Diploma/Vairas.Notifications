namespace Vairas.Notifications.Domain;

public enum NotificationStatus
{
    Pending,
    Sending,
    Sent,
    Failed,
    Cancelled,
    DeliveryUnknown,
}
