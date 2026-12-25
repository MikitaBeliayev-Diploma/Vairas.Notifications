namespace Vairas.Notifications.Persistence.Repositories;

public sealed class NotificationTemplateRepository(NotificationDbContext db) : INotificationTemplateRepository
{
    public async Task<IReadOnlyList<NotificationTemplate>> ListAsync(Guid schoolId, int limit, CancellationToken ct)
    {
        return await db
            .NotificationTemplates.Where(x => x.SchoolId == schoolId)
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.TemplateId)
            .Take(limit)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<NotificationTemplate>> ListActiveAsync(Guid schoolId, CancellationToken ct)
    {
        return await db
            .NotificationTemplates.Where(x => x.SchoolId == schoolId && x.Status == TemplateStatus.Active)
            .ToListAsync(ct);
    }

    public Task<NotificationTemplate?> FindAsync(Guid schoolId, Guid templateId, CancellationToken ct)
    {
        return db.NotificationTemplates.SingleOrDefaultAsync(
            x => x.SchoolId == schoolId && x.TemplateId == templateId,
            ct
        );
    }

    public Task<bool> ActiveExistsAsync(Guid schoolId, NotificationType type, string audience, CancellationToken ct)
    {
        return db.NotificationTemplates.AnyAsync(
            x =>
                x.SchoolId == schoolId && x.Type == type && x.Audience == audience && x.Status == TemplateStatus.Active,
            ct
        );
    }

    public void Add(NotificationTemplate template)
    {
        db.NotificationTemplates.Add(template);
    }
}
