namespace Vairas.Notifications.Business.Interfaces;

public interface INotificationTemplateRepository
{
    /// <summary>The templates of a school, oldest first, at most <paramref name="limit"/>.</summary>
    Task<IReadOnlyList<NotificationTemplate>> ListAsync(Guid schoolId, int limit, CancellationToken ct);
    Task<IReadOnlyList<NotificationTemplate>> ListActiveAsync(Guid schoolId, CancellationToken ct);
    Task<NotificationTemplate?> FindAsync(Guid schoolId, Guid templateId, CancellationToken ct);
    Task<bool> ActiveExistsAsync(Guid schoolId, NotificationType type, string audience, CancellationToken ct);
    void Add(NotificationTemplate template);
}
