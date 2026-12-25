namespace Vairas.Notifications.Business.Dtos;

/// <summary>
/// A template of a school at its current revision. It is saved as JSON with the operation receipt and returned again
/// when the command is repeated, so the names and the order of the properties must not change.
/// </summary>
public sealed record TemplateDto(
    Guid TemplateId,
    NotificationType Type,
    string SubjectTemplate,
    string BodyTemplate,
    TemplateStatus Status,
    long Revision,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string Audience = TemplateAudiences.All
);
