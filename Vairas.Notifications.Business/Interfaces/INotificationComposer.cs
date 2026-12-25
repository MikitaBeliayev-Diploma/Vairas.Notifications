namespace Vairas.Notifications.Business.Interfaces;

/// <summary>Writes the notification one recipient gets about a lesson or an assessment.</summary>
public interface INotificationComposer
{
    /// <summary>
    /// The notification for one recipient, or null when nothing is to be sent: the lesson is over, or the moment of
    /// the reminder has passed. A reminder of a lesson is due before the lesson starts; any other notification is
    /// due at once.
    /// </summary>
    Notification? Compose(
        SourceMessage message,
        SourceFact source,
        RecipientScope scope,
        ContactEvidence contact,
        NotificationType type,
        IReadOnlyList<NotificationTemplate> templates,
        DateTimeOffset now,
        bool reminder
    );
}
