namespace Vairas.Notifications.Business.Interfaces;

public interface INotificationTemplateService
{
    Task<IReadOnlyList<TemplateDto>> ListTemplatesAsync(Guid schoolId, NotificationActor actor, CancellationToken ct);
    Task<TemplateDto> GetTemplateAsync(Guid schoolId, Guid templateId, NotificationActor actor, CancellationToken ct);
    Task<MutationDto<TemplateDto>> CreateTemplateAsync(
        CreateTemplateCommand command,
        NotificationActor actor,
        CancellationToken ct
    );
    Task<MutationDto<TemplateDto>> UpdateTemplateAsync(
        UpdateTemplateCommand command,
        NotificationActor actor,
        CancellationToken ct
    );
    Task<MutationDto<TemplateDto>> ArchiveTemplateAsync(
        ArchiveTemplateCommand command,
        NotificationActor actor,
        CancellationToken ct
    );
}
