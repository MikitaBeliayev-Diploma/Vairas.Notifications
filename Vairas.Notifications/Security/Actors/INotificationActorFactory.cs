namespace Vairas.Notifications.Security.Actors;

public interface INotificationActorFactory
{
    Task<NotificationActor> CreateAsync(HttpContext http, Guid schoolId, bool administrator, CancellationToken ct);
}
