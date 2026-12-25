namespace Vairas.Notifications.Business.Interfaces;

public interface INotificationService
{
    /// <summary>AC-027: the school's recent notifications and their delivery state, newest first, for administrators.</summary>
    Task<IReadOnlyList<NotificationListItemDto>> ListNotificationsAsync(
        Guid schoolId,
        int limit,
        DateTimeOffset? before,
        NotificationActor actor,
        CancellationToken ct
    );

    /// <summary>The delivery state of one notification, for its recipient or an administrator of the school.</summary>
    Task<NotificationStatusDto> GetStatusAsync(
        Guid schoolId,
        Guid notificationId,
        NotificationActor actor,
        CancellationToken ct
    );
    Task<MutationDto<NotificationStatusDto>> CancelNotificationAsync(
        CancelNotificationCommand command,
        NotificationActor actor,
        CancellationToken ct
    );
}
